using LmpClient.Base;
using LmpClient.Utilities;
using LmpClient.Windows.Mod;
using LmpCommon.ModFile.Structure;
using LmpCommon.Xml;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LmpClient.Systems.Mod
{
    public class ModFileHandler : SubSystem<ModSystem>
    {
        private static readonly StringBuilder Sb = new StringBuilder();

        public bool ParseModFile(ModControlStructure modFileData)
        {
            if (!ModSystem.Singleton.ModControl)
                return true;

            System.ModControlData = modFileData;
            Sb.Length = 0;

            SaveCurrentModConfigurationFile();

            NormalizeModPaths(modFileData);
            if (!CheckFilesAndExpansions(modFileData))
            {
                LunaLog.LogError("[LMP]: Mod check failed!");
                LunaLog.LogError(Sb.ToString());
                ModWindow.Singleton.Display = true;
                return false;
            }

            System.SetAllowedPartsAndResources(modFileData.AllowedParts, modFileData.AllowedResources);
            LunaLog.Log("[LMP]: Mod check passed!");
            return true;
        }

        #region Check mod files

        private static string NormalizeRelativePath(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return string.Empty;

            return filePath.Replace('\\', '/').Trim().TrimStart('/').ToLowerInvariant();
        }

        private static void NormalizeModPaths(ModControlStructure modFileInfo)
        {
            modFileInfo.MandatoryPlugins?.ForEach(m => { if (m != null) m.FilePath = NormalizeRelativePath(m.FilePath); });
            modFileInfo.OptionalPlugins?.ForEach(m => { if (m != null) m.FilePath = NormalizeRelativePath(m.FilePath); });
            modFileInfo.ForbiddenPlugins?.ForEach(m => { if (m != null) m.FilePath = NormalizeRelativePath(m.FilePath); });
        }

        private static void SaveCurrentModConfigurationFile()
        {
            var tempModFilePath = CommonUtil.CombinePaths(MainSystem.KspPath, "GameData", "LunaMultiplayer", "Data", "LMPModControl.xml");
            LunaXmlSerializer.WriteToXmlFile(System.ModControlData, tempModFilePath);
        }

        private static bool CheckFilesAndExpansions(ModControlStructure modInfo)
        {
            var checkOk = true;

            var currentExpansions = System.GetInstalledExpansions() ?? new List<string>();
            var requiredExpansions = modInfo.RequiredExpansions ?? new List<string>();
            var missingExpansions = requiredExpansions.Except(currentExpansions, StringComparer.OrdinalIgnoreCase).ToArray();
            if (missingExpansions.Any())
            {
                Sb.AppendLine($"Missing {string.Join(", ", missingExpansions)} expansion/s!");
                System.MissingExpansions.AddRange(missingExpansions);
                checkOk = false;
            }

            foreach (var file in System.DllList)
            {
                checkOk &= CheckExistingFile(modInfo, file);
            }

            if (modInfo.MandatoryPlugins != null)
            {
                foreach (var requiredEntry in modInfo.MandatoryPlugins)
                {
                    if (requiredEntry != null)
                        checkOk &= CheckMandatoryFile(requiredEntry);
                }
            }

            if (modInfo.MandatoryParts != null)
            {
                foreach (var requiredEntry in modInfo.MandatoryParts)
                {
                    if (requiredEntry != null)
                        checkOk &= CheckMandatoryPart(requiredEntry);
                }
            }

            return checkOk;
        }

        private static bool CheckExistingFile(ModControlStructure modInfo, KeyValuePair<string, string> file)
        {
            var forbiddenItem = modInfo.ForbiddenPlugins?.FirstOrDefault(f => f != null && string.Equals(f.FilePath, file.Key, StringComparison.OrdinalIgnoreCase));
            if (forbiddenItem != null)
            {
                Sb.AppendLine($"Banned file {file.Key} exists on client!");
                System.ForbiddenFilesFound.Add(forbiddenItem);
                return false;
            }

            var isMandatory = modInfo.MandatoryPlugins != null && modInfo.MandatoryPlugins.Any(f => f != null && string.Equals(f.FilePath, file.Key, StringComparison.OrdinalIgnoreCase));
            var isOptional = modInfo.OptionalPlugins != null && modInfo.OptionalPlugins.Any(f => f != null && string.Equals(f.FilePath, file.Key, StringComparison.OrdinalIgnoreCase));
            if (!modInfo.AllowNonListedPlugins && !isMandatory && !isOptional)
            {
                Sb.AppendLine($"Server does not allow external plugins and file {file.Key} is neither optional nor mandatory!");
                System.NonListedFilesFound.Add(file.Key);
                return false;
            }

            return true;
        }

        private static bool CheckMandatoryFile(DllFile item)
        {
            var fileExists = System.DllList.TryGetValue(item.FilePath, out var actualSha);
            if (!fileExists)
            {
                Sb.AppendLine($"Required file {item.FilePath} is missing!");
                System.MandatoryFilesNotFound.Add(item);

                return false;
            }
            if (!string.IsNullOrEmpty(item.Sha) && !string.Equals(actualSha, item.Sha.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                Sb.AppendLine($"Required file {item.FilePath} does not match hash {item.Sha}!");
                System.MandatoryFilesDifferentSha.Add(item);

                return false;
            }

            return true;
        }

        private static bool CheckMandatoryPart(MandatoryPart requiredPart)
        {
            var partExists = PartLoader.LoadedPartsList.Any(p => p.name == requiredPart.PartName);
            if (!partExists)
            {
                Sb.AppendLine($"Required part {requiredPart.PartName} is missing!");
                System.MandatoryPartsNotFound.Add(requiredPart);

                return false;
            }

            return true;
        }

        #endregion
    }
}
