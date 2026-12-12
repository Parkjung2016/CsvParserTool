using System;
using System.Diagnostics;
using System.IO;
using System.Xml;

namespace CSVParserTool
{
    /// <summary>실행 파일 옆의 고정 XML에서 사용자 설정을 직접 읽고 저장한다.</summary>
    internal static class ToolSettingsStore
    {
        private const string SettingsFileName = "DataTool.settings.xml";
        private static readonly object Sync = new object();
        private static Snapshot current = new Snapshot();
        private static bool loaded;

        public static bool IsFirstRun { get; private set; }

        private sealed class Snapshot
        {
            public string ProjectRootPath = string.Empty;
            public string ExcelSourceFolderPath = string.Empty;
            public string UnityProjectRootPath = string.Empty;
            public string UnityExcelSourceFolderPath = string.Empty;
            public string UnrealProjectRootPath = string.Empty;
            public string UnrealExcelSourceFolderPath = string.Empty;
            public bool DarkMode;
            public string ThemeName = "Default";
            public string ExportVersion = "1.0.0";
            public string ExportPlatformName = "Unity";
            public bool ExportPlatformSelected;
            public bool RemoveOrphanArtifactsOnExport = true;
            public bool ExportVideoSoundEnabled = true;
        }

        public static string SettingsFilePath => Path.Combine(
            Path.GetDirectoryName(typeof(ToolSettingsStore).Assembly.Location),
            SettingsFileName);

        public static string ProjectRootPath
        {
            get { EnsureLoaded(); return current.ProjectRootPath; }
            set { EnsureLoaded(); current.ProjectRootPath = value ?? string.Empty; }
        }

        public static string ExcelSourceFolderPath
        {
            get { EnsureLoaded(); return current.ExcelSourceFolderPath; }
            set { EnsureLoaded(); current.ExcelSourceFolderPath = value ?? string.Empty; }
        }

        public static string GetProjectRootPath(string platformName)
        {
            EnsureLoaded();
            return IsUnreal(platformName)
                ? current.UnrealProjectRootPath
                : current.UnityProjectRootPath;
        }

        public static void SetProjectRootPath(string platformName, string value)
        {
            EnsureLoaded();
            if (IsUnreal(platformName))
                current.UnrealProjectRootPath = value ?? string.Empty;
            else
                current.UnityProjectRootPath = value ?? string.Empty;
        }

        public static string GetExcelSourceFolderPath(string platformName)
        {
            EnsureLoaded();
            return IsUnreal(platformName)
                ? current.UnrealExcelSourceFolderPath
                : current.UnityExcelSourceFolderPath;
        }

        public static void SetExcelSourceFolderPath(string platformName, string value)
        {
            EnsureLoaded();
            if (IsUnreal(platformName))
                current.UnrealExcelSourceFolderPath = value ?? string.Empty;
            else
                current.UnityExcelSourceFolderPath = value ?? string.Empty;
        }
        public static bool DarkMode
        {
            get { EnsureLoaded(); return current.DarkMode; }
            set { EnsureLoaded(); current.DarkMode = value; }
        }
        public static string ThemeName
        {
            get { EnsureLoaded(); return current.ThemeName; }
            set { EnsureLoaded(); current.ThemeName = string.IsNullOrWhiteSpace(value) ? "Default" : value; }
        }

        public static bool ExportPlatformSelected
        {
            get { EnsureLoaded(); return current.ExportPlatformSelected; }
            set { EnsureLoaded(); current.ExportPlatformSelected = value; }
        }
        public static string ExportPlatformName
        {
            get { EnsureLoaded(); return current.ExportPlatformName; }
            set { EnsureLoaded(); current.ExportPlatformName = string.IsNullOrWhiteSpace(value) ? "Unity" : value; }
        }
        public static string ExportVersion
        {
            get { EnsureLoaded(); return current.ExportVersion; }
            set { EnsureLoaded(); current.ExportVersion = string.IsNullOrWhiteSpace(value) ? "1.0.0" : value; }
        }

        public static bool RemoveOrphanArtifactsOnExport
        {
            get { EnsureLoaded(); return current.RemoveOrphanArtifactsOnExport; }
            set { EnsureLoaded(); current.RemoveOrphanArtifactsOnExport = value; }
        }

        public static bool ExportVideoSoundEnabled
        {
            get { EnsureLoaded(); return current.ExportVideoSoundEnabled; }
            set { EnsureLoaded(); current.ExportVideoSoundEnabled = value; }
        }

        public static void Load()
        {
            lock (Sync)
            {
                if (loaded)
                    return;

                try
                {
                    IsFirstRun = !File.Exists(SettingsFilePath);
                    if (!TryReadSnapshot(SettingsFilePath, out Snapshot snapshot))
                    {
                        snapshot = new Snapshot();
                        WriteSnapshot(SettingsFilePath, snapshot);
                    }
                    current = snapshot;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("사용자 설정 불러오기 실패: " + ex.Message);
                    current = new Snapshot();
                }
                finally
                {
                    loaded = true;
                }
            }
        }

        public static void Save()
        {
            EnsureLoaded();
            lock (Sync)
            {
                try
                {
                    WriteSnapshot(SettingsFilePath, current);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("사용자 설정 저장 실패: " + ex.Message);
                }
            }
        }

        private static void EnsureLoaded()
        {
            if (!loaded)
                Load();
        }

        private static bool TryReadSnapshot(string path, out Snapshot snapshot)
        {
            snapshot = null;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            try
            {
                var document = new XmlDocument { XmlResolver = null };
                using (XmlReader reader = XmlReader.Create(path, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    IgnoreComments = true,
                    IgnoreWhitespace = true
                }))
                {
                    document.Load(reader);
                }

                if (document.DocumentElement?.Name != "DataToolSettings")
                    return false;

                string Read(string name) => document.DocumentElement.SelectSingleNode(name)?.InnerText;
                string projectRoot = Read("ProjectRootPath");
                string excelSource = Read("ExcelSourceFolderPath");
                string unityProjectRoot = Read("UnityProjectRootPath");
                string unityExcelSource = Read("UnityExcelSourceFolderPath");
                string unrealProjectRoot = Read("UnrealProjectRootPath");
                string unrealExcelSource = Read("UnrealExcelSourceFolderPath");
                string darkMode = Read("DarkMode");
                string themeName = Read("ThemeName");
                string exportVersion = Read("ExportVersion");
                string exportPlatform = Read("ExportPlatform");
                string exportPlatformSelected = Read("ExportPlatformSelected");
                string removeOrphans = Read("RemoveOrphanArtifactsOnExport");
                string exportVideoSound = Read("ExportVideoSoundEnabled");
                if (projectRoot == null && excelSource == null && darkMode == null && themeName == null && exportVersion == null && removeOrphans == null)
                    return false;

                bool selectedUnreal = IsUnreal(exportPlatform);
                if (unityProjectRoot == null && unrealProjectRoot == null)
                {
                    if (selectedUnreal)
                    {
                        unrealProjectRoot = projectRoot;
                        unrealExcelSource = excelSource;
                    }
                    else
                    {
                        unityProjectRoot = projectRoot;
                        unityExcelSource = excelSource;
                    }
                }
                snapshot = new Snapshot
                {
                    ProjectRootPath = projectRoot ?? string.Empty,
                    ExcelSourceFolderPath = excelSource ?? string.Empty,
                    UnityProjectRootPath = unityProjectRoot ?? string.Empty,
                    UnityExcelSourceFolderPath = unityExcelSource ?? string.Empty,
                    UnrealProjectRootPath = unrealProjectRoot ?? string.Empty,
                    UnrealExcelSourceFolderPath = unrealExcelSource ?? string.Empty,
                    DarkMode = bool.TryParse(darkMode, out bool dark) && dark,
                    ThemeName = string.IsNullOrWhiteSpace(themeName) ? "Default" : themeName,
                    ExportVersion = string.IsNullOrWhiteSpace(exportVersion) ? "1.0.0" : exportVersion,
                    ExportPlatformName = string.IsNullOrWhiteSpace(exportPlatform) ? "Unity" : exportPlatform,
                    ExportPlatformSelected = bool.TryParse(exportPlatformSelected, out bool platformSelected)
                        ? platformSelected
                        : exportPlatform != null,
                    RemoveOrphanArtifactsOnExport = !bool.TryParse(removeOrphans, out bool remove) || remove,
                    ExportVideoSoundEnabled = !bool.TryParse(exportVideoSound, out bool soundEnabled) || soundEnabled
                };
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("사용자 설정 읽기 실패 (" + path + "): " + ex.Message);
                return false;
            }
        }

        private static void WriteSnapshot(string path, Snapshot snapshot)
        {
            string temporaryPath = path + ".tmp";
            var document = new XmlDocument { XmlResolver = null };
            XmlElement root = document.CreateElement("DataToolSettings");
            root.SetAttribute("version", "3");
            document.AppendChild(root);
            Append(document, root, "ProjectRootPath", snapshot.ProjectRootPath);
            Append(document, root, "ExcelSourceFolderPath", snapshot.ExcelSourceFolderPath);
            Append(document, root, "UnityProjectRootPath", snapshot.UnityProjectRootPath);
            Append(document, root, "UnityExcelSourceFolderPath", snapshot.UnityExcelSourceFolderPath);
            Append(document, root, "UnrealProjectRootPath", snapshot.UnrealProjectRootPath);
            Append(document, root, "UnrealExcelSourceFolderPath", snapshot.UnrealExcelSourceFolderPath);
            Append(document, root, "DarkMode", snapshot.DarkMode.ToString());
            Append(document, root, "ThemeName", snapshot.ThemeName);
            Append(document, root, "ExportVersion", snapshot.ExportVersion);
            Append(document, root, "ExportPlatform", snapshot.ExportPlatformName);
            Append(document, root, "ExportPlatformSelected", snapshot.ExportPlatformSelected.ToString());
            Append(document, root, "RemoveOrphanArtifactsOnExport", snapshot.RemoveOrphanArtifactsOnExport.ToString());
            Append(document, root, "ExportVideoSoundEnabled", snapshot.ExportVideoSoundEnabled.ToString());

            using (XmlWriter writer = XmlWriter.Create(temporaryPath, new XmlWriterSettings
            {
                Encoding = new System.Text.UTF8Encoding(false),
                Indent = true,
                NewLineChars = Environment.NewLine
            }))
            {
                document.Save(writer);
            }
            File.Copy(temporaryPath, path, true);
            File.Delete(temporaryPath);
        }

        private static bool IsUnreal(string platformName) =>
            string.Equals(platformName, "Unreal", StringComparison.OrdinalIgnoreCase);

        private static void Append(XmlDocument document, XmlElement root, string name, string value)
        {
            XmlElement element = document.CreateElement(name);
            element.InnerText = value ?? string.Empty;
            root.AppendChild(element);
        }
    }
}
