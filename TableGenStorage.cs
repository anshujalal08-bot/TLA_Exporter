using Autodesk.Revit.DB;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace PdfExporter.TableGen
{
    /// <summary>
    /// Handles persistence of TableGen items for each Revit project.
    /// Uses document path as the primary identifier for project-specific storage.
    /// Data is stored in XML files in AppData, with each project having its own file.
    /// </summary>
    public class TableGenStorage
    {
        // Static cache keyed by document path hash for reliability
        private static readonly Dictionary<string, List<TableGenItem>> _documentCache = new Dictionary<string, List<TableGenItem>>();
        private static readonly object _cacheLock = new object();
        
        // Track the last known document to detect document switches
        private static string _lastActiveDocumentKey = null;
        
        private readonly Document _doc;
        private readonly string _storageFilePath;
        private readonly string _documentKey;

        /// <summary>
        /// Gets the storage file path for debugging/logging
        /// </summary>
        public string StorageFilePath => _storageFilePath;
        
        /// <summary>
        /// Gets the document key for debugging/logging
        /// </summary>
        public string DocumentKey => _documentKey;

        public TableGenStorage(Document doc)
        {
            _doc = doc;
            _documentKey = GetDocumentKey(doc);
            _storageFilePath = GetStorageFilePath();
            
            // Track document switches to prevent cross-project data leakage
            lock (_cacheLock)
            {
                if (_lastActiveDocumentKey != null && _lastActiveDocumentKey != _documentKey)
                {
                    System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Document switch detected: {_lastActiveDocumentKey} -> {_documentKey}");
                    // Don't clear cache - each document has its own key
                }
                _lastActiveDocumentKey = _documentKey;
            }
            
            System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Initialized");
            System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Document Key: {_documentKey}");
            System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Storage Path: {_storageFilePath}");
        }

        /// <summary>
        /// Gets a unique key for the document based on its file path.
        /// This ensures each project has its own isolated storage.
        /// </summary>
        private string GetDocumentKey(Document doc)
        {
            try
            {
                // Priority 1: Use file path (most reliable for saved documents)
                string docPath = GetEffectiveDocumentPath(doc);
                if (!string.IsNullOrEmpty(docPath))
                {
                    // Create a hash of the full path for a clean key
                    string hash = ComputeHash(docPath.ToLowerInvariant());
                    System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Using path-based key: {hash}");
                    System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Path: {docPath}");
                    return $"proj_{hash}";
                }
                
                // Priority 2: For unsaved documents, create a unique key based on document identity
                // Use a combination of title and a timestamp-based identifier
                string title = doc.Title ?? "Untitled";
                
                // Remove temp file suffixes
                if (title.Contains(" - "))
                    title = title.Substring(0, title.IndexOf(" - "));
                
                // Try to get the document's GUID from its elements (more unique than ProjectInfo.UniqueId)
                string docGuid = GetDocumentGuid(doc);
                
                string safeTitle = GetSafeFileName(title);
                string key = $"unsaved_{safeTitle}_{docGuid}";
                
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Using unsaved document key: {key}");
                return key;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Error getting document key: {ex.Message}");
                // Use a timestamp-based fallback to ensure uniqueness
                return $"fallback_{DateTime.Now.Ticks}";
            }
        }

        /// <summary>
        /// Gets the effective document path, handling workshared and local files
        /// </summary>
        private string GetEffectiveDocumentPath(Document doc)
        {
            try
            {
                // For workshared documents, use the central model path
                if (doc.IsWorkshared)
                {
                    ModelPath centralPath = doc.GetWorksharingCentralModelPath();
                    if (centralPath != null)
                    {
                        string centralPathStr = ModelPathUtils.ConvertModelPathToUserVisiblePath(centralPath);
                        if (!string.IsNullOrEmpty(centralPathStr))
                        {
                            System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Using central model path: {centralPathStr}");
                            return centralPathStr;
                        }
                    }
                }
                
                // For regular documents, use the file path
                if (!string.IsNullOrEmpty(doc.PathName))
                {
                    return doc.PathName;
                }
                
                return null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Error getting document path: {ex.Message}");
                return doc.PathName; // Fallback to basic path
            }
        }

        /// <summary>
        /// Gets a unique identifier for the document by examining its elements
        /// </summary>
        private string GetDocumentGuid(Document doc)
        {
            try
            {
                // Try to use the Project Information element's UniqueId
                // Combined with title, this should be unique enough for unsaved docs
                if (doc.ProjectInformation != null)
                {
                    string projInfoId = doc.ProjectInformation.UniqueId;
                    if (!string.IsNullOrEmpty(projInfoId))
                    {
                        // Take first 8 characters of the hash for brevity
                        return ComputeHash(projInfoId).Substring(0, 8);
                    }
                }
                
                // Alternative: use document creation/modification info
                // Generate a random GUID for truly new documents
                return Guid.NewGuid().ToString("N").Substring(0, 8);
            }
            catch
            {
                return Guid.NewGuid().ToString("N").Substring(0, 8);
            }
        }

        /// <summary>
        /// Computes a short hash for a string
        /// </summary>
        private string ComputeHash(string input)
        {
            using (var md5 = MD5.Create())
            {
                byte[] inputBytes = Encoding.UTF8.GetBytes(input);
                byte[] hashBytes = md5.ComputeHash(inputBytes);
                return BitConverter.ToString(hashBytes).Replace("-", "").Substring(0, 16);
            }
        }

        /// <summary>
        /// Gets the storage file path - stored in AppData with project-specific filename
        /// </summary>
        private string GetStorageFilePath()
        {
            try
            {
                // Always use AppData for consistent, reliable storage
                string appDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TLA_Exporter",
                    "TableGen");
                
                if (!Directory.Exists(appDataFolder))
                {
                    Directory.CreateDirectory(appDataFolder);
                    System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Created directory: {appDataFolder}");
                }
                
                string fileName = $"TableGen_{_documentKey}.xml";
                return Path.Combine(appDataFolder, fileName);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Error getting storage path: {ex.Message}");
                
                // Ultimate fallback
                string tempFolder = Path.GetTempPath();
                return Path.Combine(tempFolder, $"TLA_TableGen_{_documentKey}.xml");
            }
        }

        private string GetSafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return "Untitled";
                
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                name = name.Replace(c, '_');
            }
            
            // Also replace spaces and special characters
            name = name.Replace(' ', '_');
            
            // Limit length
            if (name.Length > 50)
                name = name.Substring(0, 50);
            
            return name;
        }

        /// <summary>
        /// Clears the cache for the current document.
        /// Call this when you want to force a reload from file.
        /// </summary>
        public void ClearCache()
        {
            lock (_cacheLock)
            {
                if (_documentCache.ContainsKey(_documentKey))
                {
                    _documentCache.Remove(_documentKey);
                    System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Cache cleared for key: {_documentKey}");
                }
            }
        }

        /// <summary>
        /// Clears all cached data (for all documents).
        /// Use with caution - typically only needed during application shutdown.
        /// </summary>
        public static void ClearAllCache()
        {
            lock (_cacheLock)
            {
                _documentCache.Clear();
                _lastActiveDocumentKey = null;
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] All cache cleared");
            }
        }

        /// <summary>
        /// Save TableGen items to both cache and file storage
        /// </summary>
        public bool SaveItems(IEnumerable<TableGenItem> items)
        {
            try
            {
                var itemList = items?.ToList() ?? new List<TableGenItem>();
                
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] SaveItems called with {itemList.Count} items");
                
                // Update cache first (always succeeds)
                lock (_cacheLock)
                {
                    _documentCache[_documentKey] = new List<TableGenItem>(itemList);
                    System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Cache updated for key: {_documentKey}");
                }
                
                // Then persist to file
                return SaveItemsToFile(itemList);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] ERROR in SaveItems: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Save items to XML file
        /// </summary>
        private bool SaveItemsToFile(List<TableGenItem> items)
        {
            try
            {
                // Ensure directory exists
                string folder = Path.GetDirectoryName(_storageFilePath);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                var doc = new XmlDocument();
                
                // XML declaration
                var xmlDecl = doc.CreateXmlDeclaration("1.0", "UTF-8", null);
                doc.AppendChild(xmlDecl);
                
                var root = doc.CreateElement("TableGenData");
                doc.AppendChild(root);

                // Add metadata
                AddAttribute(doc, root, "Version", "3.0");
                AddAttribute(doc, root, "DocumentKey", _documentKey);
                AddAttribute(doc, root, "DocumentPath", GetEffectiveDocumentPath(_doc) ?? "");
                AddAttribute(doc, root, "DocumentTitle", _doc.Title ?? "");
                AddAttribute(doc, root, "LastSaved", DateTime.Now.ToString("o"));
                AddAttribute(doc, root, "ItemCount", items.Count.ToString());

                // Add items
                var itemsNode = doc.CreateElement("Items");
                root.AppendChild(itemsNode);

                foreach (var item in items)
                {
                    if (item == null) continue;
                    
                    var itemNode = doc.CreateElement("Item");
                    
                    // Core identification
                    AddElement(doc, itemNode, "UniqueId", item.UniqueId ?? Guid.NewGuid().ToString());
                    
                    // File information
                    AddElement(doc, itemNode, "FilePath", item.FilePath ?? "");
                    AddElement(doc, itemNode, "FileName", item.FileName ?? "");
                    AddElement(doc, itemNode, "WorksheetName", item.WorksheetName ?? "");
                    AddElement(doc, itemNode, "RegionName", item.RegionName ?? "");
                    AddElement(doc, itemNode, "RangeAddress", item.RangeAddress ?? "");
                    
                    // View information
                    AddElement(doc, itemNode, "ViewName", item.ViewName ?? "");
                    AddElement(doc, itemNode, "ViewType", item.ViewType.ToString());
                    AddElement(doc, itemNode, "ViewId", item.ViewId.ToString());
                    
                    // Type information
                    AddElement(doc, itemNode, "SourceType", item.SourceType.ToString());
                    AddElement(doc, itemNode, "ImportType", item.ImportType.ToString());
                    AddElement(doc, itemNode, "RangeType", item.RangeType.ToString());
                    
                    // Settings
                    AddElement(doc, itemNode, "NumberOfCopies", item.NumberOfCopies.ToString());
                    AddElement(doc, itemNode, "ViewScale", item.ViewScale.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    AddElement(doc, itemNode, "AutoSync", item.AutoSync.ToString());
                    AddElement(doc, itemNode, "ShowBorders", item.ShowBorders.ToString());
                    AddElement(doc, itemNode, "ShowHeaders", item.ShowHeaders.ToString());
                    AddElement(doc, itemNode, "ShowBackground", item.ShowBackground.ToString());
                    
                    // Position
                    AddElement(doc, itemNode, "PositionX", item.PositionX.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    AddElement(doc, itemNode, "PositionY", item.PositionY.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    
                    // Timestamps
                    AddElement(doc, itemNode, "LastModified", item.LastModified.ToString("o"));
                    AddElement(doc, itemNode, "SavedAt", DateTime.Now.ToString("o"));

                    itemsNode.AppendChild(itemNode);
                }

                // Save to file with retry logic
                int maxRetries = 3;
                for (int attempt = 1; attempt <= maxRetries; attempt++)
                {
                    try
                    {
                        doc.Save(_storageFilePath);
                        System.Diagnostics.Debug.WriteLine($"[TableGenStorage] SUCCESS - Saved {items.Count} items to {_storageFilePath}");
                        return true;
                    }
                    catch (IOException) when (attempt < maxRetries)
                    {
                        System.Diagnostics.Debug.WriteLine($"[TableGenStorage] File locked, retry {attempt}/{maxRetries}...");
                        System.Threading.Thread.Sleep(100 * attempt);
                    }
                }
                
                return false;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] ERROR saving to file: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Stack trace: {ex.StackTrace}");
                return false;
            }
        }

        private void AddElement(XmlDocument doc, XmlNode parent, string name, string value)
        {
            var element = doc.CreateElement(name);
            element.InnerText = value ?? "";
            parent.AppendChild(element);
        }
        
        private void AddAttribute(XmlDocument doc, XmlElement element, string name, string value)
        {
            var attr = doc.CreateAttribute(name);
            attr.Value = value ?? "";
            element.Attributes.Append(attr);
        }

        /// <summary>
        /// Load TableGen items - checks cache first, then file
        /// </summary>
        public List<TableGenItem> LoadItems()
        {
            try
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] LoadItems called for document key: {_documentKey}");
                
                // Check cache first
                lock (_cacheLock)
                {
                    if (_documentCache.TryGetValue(_documentKey, out var cachedItems) && cachedItems.Count > 0)
                    {
                        System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Found {cachedItems.Count} items in cache");
                        
                        // Return a copy to prevent external modification
                        var result = cachedItems.Select(CloneItem).ToList();
                        
                        // Update file status for each item
                        UpdateFileStatus(result);
                        
                        return result;
                    }
                }
                
                // Load from file
                var items = LoadItemsFromFile();
                
                // Update cache
                if (items.Count > 0)
                {
                    lock (_cacheLock)
                    {
                        _documentCache[_documentKey] = new List<TableGenItem>(items);
                    }
                }
                
                return items;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] ERROR in LoadItems: {ex.Message}");
                return new List<TableGenItem>();
            }
        }

        /// <summary>
        /// Load items from XML file with document key validation
        /// </summary>
        private List<TableGenItem> LoadItemsFromFile()
        {
            var items = new List<TableGenItem>();

            try
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Loading from file: {_storageFilePath}");
                
                if (!File.Exists(_storageFilePath))
                {
                    System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Storage file does not exist");
                    return items;
                }

                var doc = new XmlDocument();
                doc.Load(_storageFilePath);
                
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] XML file loaded successfully");

                // Validate document key matches (extra safety check)
                var root = doc.SelectSingleNode("//TableGenData");
                if (root?.Attributes?["DocumentKey"] != null)
                {
                    string storedKey = root.Attributes["DocumentKey"].Value;
                    if (!string.IsNullOrEmpty(storedKey) && storedKey != _documentKey)
                    {
                        System.Diagnostics.Debug.WriteLine($"[TableGenStorage] WARNING: Document key mismatch!");
                        System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Stored key: {storedKey}");
                        System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Current key: {_documentKey}");
                        // This shouldn't happen since file path includes the document key,
                        // but if it does, return empty to prevent cross-project contamination
                        return items;
                    }
                }

                var itemNodes = doc.SelectNodes("//Items/Item");
                if (itemNodes == null || itemNodes.Count == 0)
                {
                    System.Diagnostics.Debug.WriteLine($"[TableGenStorage] No items found in storage file");
                    return items;
                }
                
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Found {itemNodes.Count} items in file");

                foreach (XmlNode itemNode in itemNodes)
                {
                    try
                    {
                        var item = new TableGenItem
                        {
                            UniqueId = GetNodeText(itemNode, "UniqueId"),
                            ViewName = GetNodeText(itemNode, "ViewName"),
                            FilePath = GetNodeText(itemNode, "FilePath"),
                            WorksheetName = GetNodeText(itemNode, "WorksheetName"),
                            RegionName = GetNodeText(itemNode, "RegionName"),
                            RangeAddress = GetNodeText(itemNode, "RangeAddress"),
                            NumberOfCopies = GetNodeInt(itemNode, "NumberOfCopies", 1),
                            ViewScale = GetNodeDouble(itemNode, "ViewScale", 1.0),
                            AutoSync = GetNodeBool(itemNode, "AutoSync"),
                            ShowBorders = GetNodeBool(itemNode, "ShowBorders", true),
                            ShowHeaders = GetNodeBool(itemNode, "ShowHeaders", true),
                            ShowBackground = GetNodeBool(itemNode, "ShowBackground", true),
                            ViewId = GetNodeInt(itemNode, "ViewId", 0),
                            PositionX = GetNodeDouble(itemNode, "PositionX", 0),
                            PositionY = GetNodeDouble(itemNode, "PositionY", 0)
                        };

                        // Ensure UniqueId is set
                        if (string.IsNullOrEmpty(item.UniqueId))
                        {
                            item.UniqueId = Guid.NewGuid().ToString();
                        }

                        // Parse LastModified
                        var lastModStr = GetNodeText(itemNode, "LastModified");
                        if (DateTime.TryParse(lastModStr, out DateTime lastMod))
                            item.LastModified = lastMod;

                        // Parse enums safely
                        if (Enum.TryParse(GetNodeText(itemNode, "SourceType"), out SourceTypes sourceType))
                            item.SourceType = sourceType;
                        if (Enum.TryParse(GetNodeText(itemNode, "ImportType"), out ImportTypes importType))
                            item.ImportType = importType;
                        if (Enum.TryParse(GetNodeText(itemNode, "RangeType"), out RangeTypes rangeType))
                            item.RangeType = rangeType;
                        if (Enum.TryParse(GetNodeText(itemNode, "ViewType"), out ViewTypes viewType))
                            item.ViewType = viewType;

                        items.Add(item);
                        System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Loaded item: {item.FileName} / {item.WorksheetName}");
                    }
                    catch (Exception itemEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Error loading item: {itemEx.Message}");
                    }
                }
                
                // Update file status for loaded items
                UpdateFileStatus(items);

                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] Successfully loaded {items.Count} items from file");
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[TableGenStorage] ERROR loading from file: {ex.Message}");
            }

            return items;
        }

        /// <summary>
        /// Update file existence and modification status for items
        /// </summary>
        private void UpdateFileStatus(List<TableGenItem> items)
        {
            foreach (var item in items)
            {
                if (string.IsNullOrEmpty(item.FilePath))
                    continue;
                    
                try
                {
                    if (File.Exists(item.FilePath))
                    {
                        var currentModTime = File.GetLastWriteTime(item.FilePath);
                        item.NeedsUpdate = currentModTime > item.LastModified;
                        item.HasError = false;
                        item.ErrorMessage = null;
                    }
                    else
                    {
                        item.HasError = true;
                        item.ErrorMessage = "File not found";
                        item.NeedsUpdate = false;
                    }
                }
                catch (Exception ex)
                {
                    item.HasError = true;
                    item.ErrorMessage = ex.Message;
                }
            }
        }

        /// <summary>
        /// Clone a TableGenItem
        /// </summary>
        private TableGenItem CloneItem(TableGenItem source)
        {
            return new TableGenItem
            {
                UniqueId = source.UniqueId,
                ViewName = source.ViewName,
                FilePath = source.FilePath,
                WorksheetName = source.WorksheetName,
                RegionName = source.RegionName,
                RangeAddress = source.RangeAddress,
                SourceType = source.SourceType,
                ImportType = source.ImportType,
                RangeType = source.RangeType,
                ViewType = source.ViewType,
                NumberOfCopies = source.NumberOfCopies,
                ViewScale = source.ViewScale,
                LastModified = source.LastModified,
                AutoSync = source.AutoSync,
                ShowBorders = source.ShowBorders,
                ShowHeaders = source.ShowHeaders,
                ShowBackground = source.ShowBackground,
                ViewId = source.ViewId,
                PositionX = source.PositionX,
                PositionY = source.PositionY,
                HasError = source.HasError,
                ErrorMessage = source.ErrorMessage,
                NeedsUpdate = source.NeedsUpdate,
                IsSelected = source.IsSelected
            };
        }

        private string GetNodeText(XmlNode parent, string name)
        {
            var node = parent.SelectSingleNode(name);
            return node?.InnerText ?? "";
        }

        private int GetNodeInt(XmlNode parent, string name, int defaultValue = 0)
        {
            var text = GetNodeText(parent, name);
            return int.TryParse(text, out int value) ? value : defaultValue;
        }

        private double GetNodeDouble(XmlNode parent, string name, double defaultValue = 0)
        {
            var text = GetNodeText(parent, name);
            return double.TryParse(text, System.Globalization.NumberStyles.Any, 
                System.Globalization.CultureInfo.InvariantCulture, out double value) ? value : defaultValue;
        }

        private bool GetNodeBool(XmlNode parent, string name, bool defaultValue = false)
        {
            var text = GetNodeText(parent, name);
            return bool.TryParse(text, out bool value) ? value : defaultValue;
        }
        
        /// <summary>
        /// Check if storage file exists
        /// </summary>
        public bool StorageFileExists => File.Exists(_storageFilePath);
        
        /// <summary>
        /// Check if items exist in cache for this document
        /// </summary>
        public bool HasCachedItems
        {
            get
            {
                lock (_cacheLock)
                {
                    return _documentCache.TryGetValue(_documentKey, out var items) && items.Count > 0;
                }
            }
        }
        
        /// <summary>
        /// Gets diagnostic information about the current storage state
        /// </summary>
        public string GetDiagnosticInfo()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Document Key: {_documentKey}");
            sb.AppendLine($"Storage Path: {_storageFilePath}");
            sb.AppendLine($"File Exists: {StorageFileExists}");
            sb.AppendLine($"Has Cached Items: {HasCachedItems}");
            
            lock (_cacheLock)
            {
                sb.AppendLine($"Total cached documents: {_documentCache.Count}");
                foreach (var key in _documentCache.Keys)
                {
                    sb.AppendLine($"  - {key}: {_documentCache[key].Count} items");
                }
            }
            
            return sb.ToString();
        }
    }
}
