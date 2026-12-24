using Expansions;
using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Utilities;
using LmpCommon;
using LmpCommon.ModFile.Structure;
using LmpCommon.Xml;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LmpClient.Systems.Mod
{
    public class ModSystem : System<ModSystem>
    {
        #region Fields & properties

        public Dictionary<string, string> DllList { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool ModControl { get; set; } = true;

        public ModControlStructure ModControlData { get; set; }
        public List<string> AllowedParts { get; set; } = new List<string>();
        public List<string> AllowedResources { get; set; } = new List<string>();

        private HashSet<string> _allowedPartsSet = new HashSet<string>(StringComparer.Ordinal);
        private HashSet<string> _allowedResourcesSet = new HashSet<string>(StringComparer.Ordinal);
        private List<string> _cachedAllowedPartsRef;
        private int _cachedAllowedPartsCount = -1;
        private List<string> _cachedAllowedResourcesRef;
        private int _cachedAllowedResourcesCount = -1;

        public List<string> MissingExpansions { get; } = new List<string>();
        public List<ForbiddenDllFile> ForbiddenFilesFound { get; } = new List<ForbiddenDllFile>();
        public List<string> NonListedFilesFound { get; } = new List<string>();
        public List<DllFile> MandatoryFilesNotFound { get; } = new List<DllFile>();
        public List<DllFile> MandatoryFilesDifferentSha { get; } = new List<DllFile>();
        public List<MandatoryPart> MandatoryPartsNotFound { get; } = new List<MandatoryPart>();

        public ModFileHandler ModFileHandler { get; } = new ModFileHandler();

        private static readonly FieldInfo ExpansionsInfo = typeof(ExpansionsLoader).GetField("expansionsInfo", BindingFlags.NonPublic | BindingFlags.Static);

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(ModSystem);

        protected override void OnDisabled()
        {
            base.OnDisabled();
            Clear();
        }

        public override int ExecutionOrder => int.MinValue + 1;

        #endregion

        #region Public methods

        public void Clear()
        {
            ModControl = true;

            AllowedParts.Clear();
            AllowedResources.Clear();
            _allowedPartsSet.Clear();
            _allowedResourcesSet.Clear();
            _cachedAllowedPartsRef = null;
            _cachedAllowedPartsCount = -1;
            _cachedAllowedResourcesRef = null;
            _cachedAllowedResourcesCount = -1;
            MissingExpansions.Clear();
            ForbiddenFilesFound.Clear();
            NonListedFilesFound.Clear();
            MandatoryFilesNotFound.Clear();
            MandatoryFilesDifferentSha.Clear();
            MandatoryPartsNotFound.Clear();

            ModControlData = null;
        }

        public void SetAllowedPartsAndResources(List<string> allowedParts, List<string> allowedResources)
        {
            AllowedParts = allowedParts ?? new List<string>();
            AllowedResources = allowedResources ?? new List<string>();
            RefreshAllowedPartsSet();
            RefreshAllowedResourcesSet();
        }

        public bool IsPartAllowed(string partName)
        {
            if (string.IsNullOrEmpty(partName)) return false;
            if (!ReferenceEquals(AllowedParts, _cachedAllowedPartsRef) || (AllowedParts?.Count ?? -1) != _cachedAllowedPartsCount)
                RefreshAllowedPartsSet();
            return _allowedPartsSet.Contains(partName);
        }

        public bool IsResourceAllowed(string resourceName)
        {
            if (string.IsNullOrEmpty(resourceName)) return false;
            if (!ReferenceEquals(AllowedResources, _cachedAllowedResourcesRef) || (AllowedResources?.Count ?? -1) != _cachedAllowedResourcesCount)
                RefreshAllowedResourcesSet();
            return _allowedResourcesSet.Contains(resourceName);
        }

        private void RefreshAllowedPartsSet()
        {
            _allowedPartsSet = AllowedParts != null
                ? new HashSet<string>(AllowedParts, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            _cachedAllowedPartsRef = AllowedParts;
            _cachedAllowedPartsCount = AllowedParts?.Count ?? -1;
        }

        private void RefreshAllowedResourcesSet()
        {
            _allowedResourcesSet = AllowedResources != null
                ? new HashSet<string>(AllowedResources, StringComparer.Ordinal)
                : new HashSet<string>(StringComparer.Ordinal);
            _cachedAllowedResourcesRef = AllowedResources;
            _cachedAllowedResourcesCount = AllowedResources?.Count ?? -1;
        }

        public void BuildDllFileList()
        {
            DllList.Clear();

            foreach (var modFile in GetModFiles())
            {
                var fileHash = Common.CalculateSha256FileHash(modFile);
                DllList[GetRelativePath(modFile)] = fileHash;
            }
        }

        public void GenerateModControlFile(bool appendSha)
        {
            var modCtrlStructure = new ModControlStructure
            {
                RequiredExpansions = GetInstalledExpansions()
            };

            modCtrlStructure.AllowedParts.AddRange(PartLoader.LoadedPartsList.Select(p => p.name).Distinct());
            modCtrlStructure.AllowedResources.AddRange(PartResourceLibrary.Instance.resourceDefinitions.Cast<PartResourceDefinition>().Select(r => r.name).Distinct());

            foreach (var modFile in GetModFiles())
            {
                string fileVersion;
                try
                {
                    fileVersion = FileVersionInfo.GetVersionInfo(modFile).FileVersion;
                }
                catch (Exception)
                {
                    fileVersion = "unknown";
                }

                modCtrlStructure.OptionalPlugins.Add(new DllFile
                {
                    FilePath = GetRelativePath(modFile),
                    Sha = appendSha ? Common.CalculateSha256FileHash(modFile) : string.Empty,
                    Text = $"{Path.GetFileNameWithoutExtension(modFile)}. Version: {fileVersion}"
                });
            }

            LunaXmlSerializer.WriteToXmlFile(modCtrlStructure, CommonUtil.CombinePaths(MainSystem.KspPath, "LMPModControl.xml"));
            LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.ModFileGenerated, 5f, ScreenMessageStyle.UPPER_CENTER);
        }

        public void CheckCommonStockParts()
        {
            var missingPartsCount = 0;
            var missingResourcesCount = 0;
            var modFile = new ModControlStructure();
            modFile.SetDefaultAllowedParts();
            modFile.SetDefaultAllowedResources();

            LunaLog.Log("[LMP]: Missing parts start");
            foreach (var part in PartLoader.LoadedPartsList.Where(p => !modFile.AllowedParts.Contains(p.name)))
            {
                missingPartsCount++;
                LunaLog.Log($"[LMP]: Missing part: '{part.name}'");
            }
            LunaLog.Log("[LMP]: Missing parts end");

            LunaLog.Log("[LMP]: Missing resources start");
            foreach (var resource in PartResourceLibrary.Instance.resourceDefinitions.Cast<PartResourceDefinition>().Select(r => r.name)
                .Where(r => !modFile.AllowedResources.Contains(r)))
            {
                missingResourcesCount++;
                LunaLog.Log($"[LMP]: Missing resource: '{resource}'");
            }
            LunaLog.Log("[LMP]: Missing resources end");

            if (missingPartsCount > 0 && missingResourcesCount <= 0)
            {
                LunaScreenMsg.PostScreenMessage($"{missingPartsCount} missing part(s) from Common.dll printed to log ({PartLoader.LoadedPartsList.Count} total)",
                    5f, ScreenMessageStyle.UPPER_CENTER);
            }
            else if (missingPartsCount <= 0 && missingResourcesCount <= 0)
            {
                LunaScreenMsg.PostScreenMessage("No missing parts/resources from Common.dll", 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            else if (missingPartsCount <= 0 && missingResourcesCount > 0)
            {
                LunaScreenMsg.PostScreenMessage($"{missingResourcesCount} missing resources from Common.dll printed to log ({PartResourceLibrary.Instance.resourceDefinitions.Count} total)", 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            else
            {
                LunaScreenMsg.PostScreenMessage($"{missingPartsCount} missing part(s) from Common.dll printed to log ({PartLoader.LoadedPartsList.Count} total). " +
                    $"{missingResourcesCount} missing resources from Common.dll printed to log ({PartResourceLibrary.Instance.resourceDefinitions.Count} total)",
                    5f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        public IEnumerable<string> GetBannedPartsFromPartNames(IEnumerable<string> partNames)
        {
            if (!ModControl || ModControlData == null || partNames == null)
                return Enumerable.Empty<string>();

            return partNames.Where(p => !IsPartAllowed(p)).Distinct().ToList();
        }

        public IEnumerable<string> GetBannedResourcesFromResourceNames(IEnumerable<string> resourceNames)
        {
            if (!ModControl || ModControlData == null || resourceNames == null)
                return Enumerable.Empty<string>();

            return resourceNames.Where(r => !IsResourceAllowed(r)).Distinct().ToList();
        }

        public List<string> GetInstalledExpansions()
        {
            try
            {
                var expansionsInfo = ExpansionsInfo?.GetValue(ExpansionsLoader.Instance);
                if (expansionsInfo != null)
                {
                    var type = expansionsInfo.GetType();
                    if (type.GetProperty("Keys")?.GetValue(expansionsInfo, null) is ICollection<string> keys)
                    {
                        return keys.ToList();
                    }
                }
            }
            catch (Exception ex)
            {
                LunaLog.LogWarning($"[LMP]: Could not inspect installed expansions: {ex.Message}");
            }

            return new List<string>();
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Return the *.dll files that you have in GameData subdirectories except the ones from LMP, 000_Harmony, and Squad
        /// </summary>
        /// <returns></returns>
        private static IEnumerable<string> GetModFiles()
        {
            var gameDataDir = CommonUtil.CombinePaths(MainSystem.KspPath, "GameData");
            if (!Directory.Exists(gameDataDir))
                yield break;

            foreach (var modDirectory in Directory.GetDirectories(gameDataDir))
            {
                var relPathFolder = Path.GetFileName(modDirectory);
                if (string.IsNullOrEmpty(relPathFolder)
                    || relPathFolder.StartsWith("squad", StringComparison.OrdinalIgnoreCase)
                    || relPathFolder.StartsWith("lunamultiplayer", StringComparison.OrdinalIgnoreCase)
                    || relPathFolder.Equals("000_harmony", StringComparison.OrdinalIgnoreCase))
                    continue;

                var filesInModFolder = Directory.GetFiles(modDirectory, "*.dll", SearchOption.AllDirectories);
                foreach (var file in filesInModFolder)
                {
                    yield return file;
                }
            }
        }

        private static string GetRelativePath(string file)
        {
            var gameDataDir = CommonUtil.CombinePaths(MainSystem.KspPath, "GameData")
                .Replace('\\', '/')
                .TrimEnd('/') + "/";
            var normalizedFile = file.Replace('\\', '/');

            if (normalizedFile.StartsWith(gameDataDir, StringComparison.OrdinalIgnoreCase))
                return normalizedFile.Substring(gameDataDir.Length).ToLowerInvariant();

            var lower = normalizedFile.ToLowerInvariant();
            var idx = lower.LastIndexOf("/gamedata/", StringComparison.Ordinal);
            if (idx >= 0)
                return lower.Substring(idx + "/gamedata/".Length);

            return lower.TrimStart('/');
        }

        #endregion
    }
}
