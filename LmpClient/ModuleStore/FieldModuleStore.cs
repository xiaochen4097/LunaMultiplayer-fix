using LmpClient.Extensions;
using LmpClient.ModuleStore.Structures;
using LmpClient.Utilities;
using LmpCommon.Xml;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LmpClient.ModuleStore
{
    /// <summary>
    /// This storage class stores all the fields that have the "ispersistent" as true. And also the customizations to the part modules
    /// When we run trough all the part modules looking for changes we will get the fields to check from this class.
    /// Also we will use the customization methods to act accordingly
    /// </summary>
    public class FieldModuleStore
    {
        private static readonly string CustomPartSyncFolder = CommonUtil.CombinePaths(MainSystem.KspPath, "GameData", "LunaMultiplayer", "PartSync");
        private static readonly string GameDataFolder = CommonUtil.CombinePaths(MainSystem.KspPath, "GameData");

        private static readonly object PartModuleTypesLock = new object();
        private static Type[] _cachedPartModuleTypes;

        /// <summary>
        /// Here we store our customized part modules behaviors
        /// </summary>
        public static Dictionary<string, ModuleDefinition> CustomizedModuleBehaviours = new Dictionary<string, ModuleDefinition>();

        /// <summary>
        /// Safely discovers and caches all loaded types that inherit from <see cref="PartModule"/> across all assemblies.
        /// Uses <see cref="AssemblyExtension.GetLoadableTypes"/> per assembly so optional missing dependencies in any mod
        /// never abort discovery.
        /// </summary>
        public static Type[] GetAllPartModuleTypes()
        {
            if (_cachedPartModuleTypes != null)
                return _cachedPartModuleTypes;

            lock (PartModuleTypesLock)
            {
                if (_cachedPartModuleTypes != null)
                    return _cachedPartModuleTypes;

                var discovered = new List<Type>();
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (assembly == null) continue;
                    try
                    {
                        foreach (var type in assembly.GetLoadableTypes())
                        {
                            if (type != null && type.IsClass && type.IsSubclassOf(typeof(PartModule)))
                                discovered.Add(type);
                        }
                    }
                    catch (Exception ex)
                    {
                        LunaLog.LogWarning($"[LMP]: Skipping assembly '{assembly.FullName}' during PartModule scan: {ex.Message}");
                    }
                }

                _cachedPartModuleTypes = discovered.ToArray();
                return _cachedPartModuleTypes;
            }
        }

        /// <summary>
        /// Reads the module customizations xml from both LunaMultiplayer/PartSync and third-party GameData/*/LmpPartSync folders.
        /// Resolves multi-level inheritance chains so mod subclasses (e.g. ModuleEnginesRF, ModuleROSolar, FissionReactor)
        /// inherit all specialized ancestor customizations without broadcasting PartModule.xml onto unrelated mods.
        /// </summary>
        public static void ReadCustomizationXml()
        {
            var definitions = new Dictionary<string, ModuleDefinition>(StringComparer.Ordinal);
            var xmlFiles = DiscoverPartSyncXmlFiles();
            var loadedCount = 0;

            foreach (var file in xmlFiles)
            {
                try
                {
                    var moduleDefinition = LunaXmlSerializer.ReadXmlFromPath<ModuleDefinition>(file);
                    if (moduleDefinition == null)
                        continue;

                    if (string.IsNullOrWhiteSpace(moduleDefinition.ModuleName))
                        moduleDefinition.ModuleName = Path.GetFileNameWithoutExtension(file);
                    else
                        moduleDefinition.ModuleName = moduleDefinition.ModuleName.Trim();

                    if (definitions.TryGetValue(moduleDefinition.ModuleName, out var existing))
                    {
                        existing.MergeWith(moduleDefinition);
                    }
                    else
                    {
                        definitions.Add(moduleDefinition.ModuleName, moduleDefinition);
                    }

                    loadedCount++;
                }
                catch (Exception ex)
                {
                    LunaLog.LogWarning($"[LMP]: Failed to load PartSync XML '{file}': {ex.Message}");
                }
            }

            CustomizedModuleBehaviours = definitions;

            var partModuleTypes = GetAllPartModuleTypes();
            var typesByName = new Dictionary<string, List<Type>>(StringComparer.Ordinal);
            foreach (var type in partModuleTypes)
            {
                if (!typesByName.TryGetValue(type.Name, out var list))
                {
                    list = new List<Type>();
                    typesByName.Add(type.Name, list);
                }
                list.Add(type);
            }

            // Pass 1: Merge all ancestor customizations (including PartModule.xml) into explicitly defined XML modules.
            var explicitKeys = CustomizedModuleBehaviours.Keys.ToList();
            foreach (var moduleName in explicitKeys)
            {
                if (!typesByName.TryGetValue(moduleName, out var matchingTypes))
                    continue;

                var moduleDef = CustomizedModuleBehaviours[moduleName];
                foreach (var moduleClass in matchingTypes)
                {
                    AddParentsCustomizations(moduleDef, moduleClass);
                }
            }

            // Pass 2: Synthesize cloned ModuleDefinitions for multi-level subclasses of specialized customized bases
            // (excluding bare PartModule.xml so unrelated third-party PartModules are not indiscriminately transpiled).
            var inheritedCount = 0;
            foreach (var candidateType in partModuleTypes)
            {
                if (CustomizedModuleBehaviours.ContainsKey(candidateType.Name))
                    continue;

                var specializedAncestors = CollectSpecializedCustomizedAncestors(candidateType);
                if (specializedAncestors.Count == 0)
                    continue;

                var synthesized = new ModuleDefinition { ModuleName = candidateType.Name };
                foreach (var ancestorDef in specializedAncestors)
                {
                    synthesized.MergeWith(ancestorDef);
                }

                if (CustomizedModuleBehaviours.TryGetValue(nameof(PartModule), out var basePartModuleDef))
                {
                    synthesized.MergeWith(basePartModuleDef);
                }

                CustomizedModuleBehaviours.Add(candidateType.Name, synthesized);
                inheritedCount++;
            }

            foreach (var module in CustomizedModuleBehaviours.Values)
                module.Init();

            LunaLog.Log($"[LMP]: Loaded {loadedCount} PartSync XML file(s) ({explicitKeys.Count} explicit module(s), {inheritedCount} inherited mod subclass(es)).");
        }

        private static List<string> DiscoverPartSyncXmlFiles()
        {
            var results = new List<string>();

            if (Directory.Exists(CustomPartSyncFolder))
            {
                try
                {
                    var builtIn = Directory.GetFiles(CustomPartSyncFolder, "*.xml", SearchOption.AllDirectories);
                    Array.Sort(builtIn, StringComparer.OrdinalIgnoreCase);
                    results.AddRange(builtIn);
                }
                catch (Exception ex)
                {
                    LunaLog.LogWarning($"[LMP]: Failed to enumerate '{CustomPartSyncFolder}': {ex.Message}");
                }
            }

            // Auto-discover mod-shipped LmpPartSync/*.xml folders under GameData/<Mod>/...
            if (Directory.Exists(GameDataFolder))
            {
                try
                {
                    var modDirs = Directory.GetDirectories(GameDataFolder);
                    Array.Sort(modDirs, StringComparer.OrdinalIgnoreCase);
                    foreach (var modDir in modDirs)
                    {
                        var folderName = Path.GetFileName(modDir);
                        if (string.IsNullOrEmpty(folderName)
                            || folderName.Equals("LunaMultiplayer", StringComparison.OrdinalIgnoreCase)
                            || folderName.Equals("Squad", StringComparison.OrdinalIgnoreCase)
                            || folderName.Equals("SquadExpansion", StringComparison.OrdinalIgnoreCase)
                            || folderName.Equals("000_Harmony", StringComparison.OrdinalIgnoreCase))
                            continue;

                        try
                        {
                            var syncDirs = Directory.GetDirectories(modDir, "LmpPartSync", SearchOption.AllDirectories);
                            Array.Sort(syncDirs, StringComparer.OrdinalIgnoreCase);
                            foreach (var syncDir in syncDirs)
                            {
                                var files = Directory.GetFiles(syncDir, "*.xml", SearchOption.AllDirectories);
                                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                                results.AddRange(files);
                            }
                        }
                        catch (Exception ex)
                        {
                            LunaLog.LogWarning($"[LMP]: Failed to scan LmpPartSync in '{modDir}': {ex.Message}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    LunaLog.LogWarning($"[LMP]: Failed to scan GameData for LmpPartSync folders: {ex.Message}");
                }
            }

            return results;
        }

        /// <summary>
        /// Walks the full inheritance chain of <paramref name="candidateType"/> from nearest base class upward,
        /// collecting customized <see cref="ModuleDefinition"/>s for specialized <see cref="PartModule"/> subclasses
        /// (stopping before bare <see cref="PartModule"/>).
        /// </summary>
        private static List<ModuleDefinition> CollectSpecializedCustomizedAncestors(Type candidateType)
        {
            var ancestors = new List<ModuleDefinition>();
            var current = candidateType.BaseType;
            while (current != null && current != typeof(PartModule) && current != typeof(MonoBehaviour) && current != typeof(object))
            {
                if (CustomizedModuleBehaviours.TryGetValue(current.Name, out var ancestorDef))
                {
                    ancestors.Add(ancestorDef);
                }
                current = current.BaseType;
            }
            return ancestors;
        }

        /// <summary>
        /// Here we add the PARENT customizations to this moduleDefinition.
        /// Example: ModuleEnginesRF inherits from ModuleEnginesSolver -> ModuleEnginesFX -> ModuleEngines -> PartModule.
        /// All customized ancestor fields and methods are merged in nearest-to-farthest order.
        /// </summary>
        private static void AddParentsCustomizations(ModuleDefinition moduleDefinition, Type moduleClass)
        {
            if (moduleClass.BaseType == null || moduleClass.BaseType == typeof(MonoBehaviour) || moduleClass.BaseType == typeof(object))
                return;

            if (CustomizedModuleBehaviours.TryGetValue(moduleClass.BaseType.Name, out var parentModule))
            {
                moduleDefinition.MergeWith(parentModule);
            }

            AddParentsCustomizations(moduleDefinition, moduleClass.BaseType);
        }
    }
}
