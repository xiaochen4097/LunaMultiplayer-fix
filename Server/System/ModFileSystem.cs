using LmpCommon.ModFile.Structure;
using LmpCommon.Xml;
using Server.Context;
using Server.Log;
using System;
using System.Collections.Generic;

namespace Server.System
{
    public class ModFileSystem
    {
        public static ModControlStructure ModControl { get; private set; }
        public static HashSet<string> AllowedPartsSet { get; private set; } = new HashSet<string>(StringComparer.Ordinal);
        private static int _cachedAllowedPartsCount = -1;
        private static List<string> _cachedAllowedPartsRef;

        public static void GenerateNewModFile()
        {
            var defaultModFile = new ModControlStructure();
            defaultModFile.SetDefaultAllowedParts();
            defaultModFile.SetDefaultAllowedResources();

            FileHandler.WriteToFile(ServerContext.ModFilePath, LunaXmlSerializer.SerializeToXml(defaultModFile));
        }

        public static void LoadModFile()
        {
            try
            {
                ModControl = LunaXmlSerializer.ReadXmlFromPath<ModControlStructure>(ServerContext.ModFilePath);
                NormalizeModControlPaths(ModControl);
                RefreshAllowedPartsCache();
            }
            catch (Exception)
            {
                LunaLog.Error("Cannot read LMPModControl file. Will load the default one. Please regenerate it");
                ModControl = new ModControlStructure();
                RefreshAllowedPartsCache();
            }
        }

        public static bool IsPartAllowed(string partName)
        {
            var allowedList = ModControl?.AllowedParts;
            if (allowedList == null)
                return true;

            if (!ReferenceEquals(allowedList, _cachedAllowedPartsRef) || allowedList.Count != _cachedAllowedPartsCount)
                RefreshAllowedPartsCache();

            return !string.IsNullOrEmpty(partName) && AllowedPartsSet.Contains(partName);
        }

        private static void RefreshAllowedPartsCache()
        {
            var allowedList = ModControl?.AllowedParts;
            if (allowedList == null)
            {
                AllowedPartsSet = new HashSet<string>(StringComparer.Ordinal);
                _cachedAllowedPartsRef = null;
                _cachedAllowedPartsCount = -1;
                return;
            }

            AllowedPartsSet = new HashSet<string>(allowedList, StringComparer.Ordinal);
            _cachedAllowedPartsRef = allowedList;
            _cachedAllowedPartsCount = allowedList.Count;
        }

        private static void NormalizeModControlPaths(ModControlStructure modControl)
        {
            if (modControl == null) return;

            NormalizeDllPaths(modControl.MandatoryPlugins);
            NormalizeDllPaths(modControl.OptionalPlugins);
            if (modControl.ForbiddenPlugins != null)
            {
                foreach (var item in modControl.ForbiddenPlugins)
                {
                    if (item != null && item.FilePath != null)
                        item.FilePath = NormalizeRelativePath(item.FilePath);
                }
            }
        }

        private static void NormalizeDllPaths(List<DllFile> files)
        {
            if (files == null) return;
            foreach (var item in files)
            {
                if (item != null && item.FilePath != null)
                    item.FilePath = NormalizeRelativePath(item.FilePath);
            }
        }

        private static string NormalizeRelativePath(string path)
        {
            return path.Replace('\\', '/').Trim().TrimStart('/');
        }
    }
}