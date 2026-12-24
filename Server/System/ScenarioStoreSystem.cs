using LunaConfigNode;
using LunaConfigNode.CfgNode;
using Server.Log;
using Server.Settings.Structures;
using Server.System.Scenario;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// ReSharper disable InconsistentlySynchronizedField

namespace Server.System
{
    /// <summary>
    /// Here we keep a copy of all the scnarios modules in ConfigNode format and we also save them to files at a specified rate
    /// </summary>
    public static class ScenarioStoreSystem
    {
        private static readonly HashSet<string> ServerManagedScenarios = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ContractSystem",
            "ProgressTracking",
            "ScenarioDestructibles",
            "ScenarioUpgradeableFacilities",
            "Funding",
            "Reputation",
            "ResearchAndDevelopment",
            "StrategySystem"
        };

        public static ConcurrentDictionary<string, ConfigNode> CurrentScenarios = new ConcurrentDictionary<string, ConfigNode>();

        /// <summary>
        /// Authoritative lossless raw ConfigNode text for non-server-managed scenarios (all third-party mod scenarios
        /// and non-patched stock scenarios). Storing raw text avoids LunaConfigNode treating literal '{'/' }' inside
        /// mod JSON/script values as structural ConfigNode braces.
        /// </summary>
        public static ConcurrentDictionary<string, string> RawScenarios = new ConcurrentDictionary<string, string>();

        private static readonly object BackupLock = new object();

        public static bool IsServerManagedScenario(string scenarioName)
        {
            return !string.IsNullOrEmpty(scenarioName) && ServerManagedScenarios.Contains(scenarioName);
        }

        public static void Clear()
        {
            CurrentScenarios.Clear();
            RawScenarios.Clear();
        }

        internal static string StripOuterBraces(string rawText)
        {
            var trimmed = (rawText ?? string.Empty).Trim();
            if (trimmed.StartsWith("{") && trimmed.EndsWith("}"))
                trimmed = trimmed.Substring(1, trimmed.Length - 2).Trim();
            return trimmed;
        }

        internal static ConfigNode TryParseScenarioConfigNode(string scenarioName, string rawText)
        {
            try
            {
                return new ConfigNode(rawText) { Name = scenarioName };
            }
            catch (Exception e)
            {
                LunaLog.Debug($"Scenario '{scenarioName}' could not be parsed by LunaConfigNode ({e.Message}); preserving lossless raw text.");
                return new ConfigNode(string.Empty) { Name = scenarioName };
            }
        }

        /// <summary>
        /// Returns a scenario as text for sending to clients.
        /// Must NOT have outer { } braces — KSP's RecurseFormat treats bare lines as
        /// root-level key-value pairs, which is what ProtoScenarioModule expects.
        /// Wrapping in braces would nest everything in an unnamed child node,
        /// causing node.GetValue("name") to return null on the client.
        /// </summary>
        public static string GetScenarioInConfigNodeFormat(string scenarioName)
        {
            lock (ScenarioDataUpdater.GetScenarioLock(scenarioName))
            {
                if (!CurrentScenarios.TryGetValue(scenarioName, out var scenario))
                    return null;

                if (!IsServerManagedScenario(scenarioName) && RawScenarios.TryGetValue(scenarioName, out var rawText))
                    return rawText;

                return scenario.ToString();
            }
        }

        /// <summary>
        /// Load the stored scenarios into the dictionary
        /// </summary>
        public static void LoadExistingScenarios(bool createdFromScratch)
        {
            ChangeExistingScenarioFormats();
            lock (BackupLock)
            {
                if (Directory.Exists(ScenarioSystem.ScenariosPath))
                {
                    foreach (var file in Directory.GetFiles(ScenarioSystem.ScenariosPath).Where(f => string.Equals(Path.GetExtension(f), ScenarioSystem.ScenarioFileFormat, StringComparison.OrdinalIgnoreCase)))
                    {
                        try
                        {
                            var scenarioName = Path.GetFileNameWithoutExtension(file);
                            var raw = StripOuterBraces(File.ReadAllText(file));

                            if (IsServerManagedScenario(scenarioName))
                            {
                                CurrentScenarios.TryAdd(scenarioName, new ConfigNode(raw) { Name = scenarioName });
                            }
                            else
                            {
                                RawScenarios[scenarioName] = raw;
                                CurrentScenarios.TryAdd(scenarioName, TryParseScenarioConfigNode(scenarioName, raw));
                            }
                        }
                        catch (Exception e)
                        {
                            LunaLog.Error($"Error loading scenario file '{file}': {e}");
                        }
                    }
                }

                // Repair any ContractSystem scenario produced by older LMP builds so
                // that finished missions appear in Mission Control's Archived tab.
                if (CurrentScenarios.TryGetValue("ContractSystem", out var contractsScenario))
                {
                    ScenarioDataUpdater.MigrateContractsScenario(contractsScenario);
                }

                // Strip duplicate crew item entries that older builds (or pre-dedupe
                // sessions) accumulated under each Progress sub-node. Left in place these
                // cause client scene transitions to take 20-30+ seconds because KSP saves
                // the entire scenario on every transition (see issue #542).
                if (CurrentScenarios.TryGetValue("ProgressTracking", out var progressTrackingScenario))
                {
                    ScenarioDataUpdater.MigrateProgressTrackingScenario(progressTrackingScenario);
                }

                if (createdFromScratch)
                {
                    ScenarioDataUpdater.WriteScienceDataToFile(GameplaySettings.SettingsStore.StartingScience);
                    ScenarioDataUpdater.WriteReputationDataToFile(GameplaySettings.SettingsStore.StartingReputation);
                    ScenarioDataUpdater.WriteFundsDataToFile(GameplaySettings.SettingsStore.StartingFunds);
                }
            }
        }

        /// <summary>
        /// Transform OLD Xml scenarios into the new format
        /// TODO: Remove this for next version
        /// </summary>
        public static void ChangeExistingScenarioFormats()
        {
            if (!Directory.Exists(ScenarioSystem.ScenariosPath))
                return;

            lock (BackupLock)
            {
                foreach (var file in Directory.GetFiles(ScenarioSystem.ScenariosPath).Where(f => string.Equals(Path.GetExtension(f), ".xml", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        var vesselAsCfgNode = XmlConverter.ConvertToConfigNode(FileHandler.ReadFileText(file));
                        FileHandler.WriteToFile(file.Replace(".xml", ".txt"), vesselAsCfgNode);
                        FileHandler.FileDelete(file);
                    }
                    catch (Exception e)
                    {
                        LunaLog.Error($"Error converting scenario file '{file}': {e}");
                    }
                }
            }
        }

        /// <summary>
        /// Actually performs the backup of the scenarios to file
        /// </summary>
        public static void BackupScenarios()
        {
            var scenarios = CurrentScenarios.ToArray();
            foreach (var scenario in scenarios)
            {
                try
                {
                    string serialized;
                    lock (ScenarioDataUpdater.GetScenarioLock(scenario.Key))
                    {
                        if (!CurrentScenarios.TryGetValue(scenario.Key, out var current) || !ReferenceEquals(current, scenario.Value))
                            continue;

                        serialized = !IsServerManagedScenario(scenario.Key) && RawScenarios.TryGetValue(scenario.Key, out var rawText)
                            ? rawText
                            : current.ToString();
                    }

                    lock (BackupLock)
                    {
                        FileHandler.WriteToFile(Path.Combine(ScenarioSystem.ScenariosPath, $"{scenario.Key}{ScenarioSystem.ScenarioFileFormat}"), serialized);
                    }
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error backing up scenario '{scenario.Key}': {e}");
                }
            }
        }
    }
}
