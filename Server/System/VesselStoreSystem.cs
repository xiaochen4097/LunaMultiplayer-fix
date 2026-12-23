using LunaConfigNode;
using Server.Context;
using Server.Log;
using Server.System.Vessel;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// Here we keep a copy of all the player vessels in <see cref="Vessel"/> format and we also save them to files at a specified rate
    /// </summary>
    public static class VesselStoreSystem
    {
        public const string VesselFileFormat = ".txt";
        public static string VesselsPath = Path.Combine(ServerContext.UniverseDirectory, "Vessels");

        public static ConcurrentDictionary<Guid, Vessel.Classes.Vessel> CurrentVessels = new ConcurrentDictionary<Guid, Vessel.Classes.Vessel>();

        private static readonly object BackupLock = new object();

        public static bool VesselExists(Guid vesselId) => CurrentVessels.ContainsKey(vesselId);

        /// <summary>
        /// Removes a vessel from the store
        /// </summary>
        public static void RemoveVessel(Guid vesselId)
        {
            CurrentVessels.TryRemove(vesselId, out _);
            BackupSystem.MarkDirty();

            _ = VesselDataUpdater.RunTrackedAsync(() =>
            {
                lock (BackupLock)
                {
                    if (!CurrentVessels.ContainsKey(vesselId))
                        FileHandler.FileDelete(Path.Combine(VesselsPath, $"{vesselId}{VesselFileFormat}"));
                }
            }, $"RemoveVessel({vesselId})");
        }

        /// <summary>
        /// Returns a vessel in the standard KSP format
        /// </summary>
        public static string GetVesselInConfigNodeFormat(Guid vesselId)
        {
            lock (VesselDataUpdater.GetVesselLock(vesselId))
            {
                return CurrentVessels.TryGetValue(vesselId, out var vessel) ?
                    vessel.ToString() : null;
            }
        }

        /// <summary>
        /// Load the stored vessels into the dictionary
        /// </summary>
        public static void LoadExistingVessels()
        {
            if (!Directory.Exists(VesselsPath))
                return;

            ChangeExistingVesselFormats();
            var loadedCount = 0;
            lock (BackupLock)
            {
                foreach (var file in Directory.GetFiles(VesselsPath).Where(f => string.Equals(Path.GetExtension(f), VesselFileFormat, StringComparison.OrdinalIgnoreCase)))
                {
                    if (!Guid.TryParse(Path.GetFileNameWithoutExtension(file), out var vesselId))
                        continue;

                    try
                    {
                        CurrentVessels[vesselId] = new Vessel.Classes.Vessel(FileHandler.ReadFileText(file));
                        loadedCount++;
                    }
                    catch (Exception e)
                    {
                        LunaLog.Error($"Error loading vessel file '{file}': {e}");
                    }
                }
            }

            LunaLog.Normal($"Loaded {loadedCount} vessel(s) from {VesselsPath}");
        }

        /// <summary>
        /// Transform OLD Xml vessels into the new format
        /// TODO: Remove this for next version
        /// </summary>
        public static void ChangeExistingVesselFormats()
        {
            if (!Directory.Exists(VesselsPath))
                return;

            lock (BackupLock)
            {
                foreach (var file in Directory.GetFiles(VesselsPath).Where(f => string.Equals(Path.GetExtension(f), ".xml", StringComparison.OrdinalIgnoreCase)))
                {
                    try
                    {
                        if (Guid.TryParse(Path.GetFileNameWithoutExtension(file), out var vesselId))
                        {
                            var vesselAsCfgNode = XmlConverter.ConvertToConfigNode(FileHandler.ReadFileText(file));
                            FileHandler.WriteToFile(file.Replace(".xml", ".txt"), vesselAsCfgNode);
                        }

                        FileHandler.FileDelete(file);
                    }
                    catch (Exception e)
                    {
                        LunaLog.Error($"Error converting vessel file '{file}': {e}");
                    }
                }
            }
        }

        /// <summary>
        /// Actually performs the backup of the vessels to file
        /// </summary>
        public static void BackupVessels()
        {
            foreach (var vessel in CurrentVessels.ToArray())
            {
                try
                {
                    string serialized;
                    lock (VesselDataUpdater.GetVesselLock(vessel.Key))
                    {
                        if (!CurrentVessels.TryGetValue(vessel.Key, out var current) || !ReferenceEquals(current, vessel.Value))
                            continue;

                        serialized = current.ToString();
                    }

                    PersistVesselSnapshot(vessel.Key, vessel.Value, serialized);
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error backing up vessel {vessel.Key}: {e}");
                }
            }
        }

        /// <summary>
        /// Writes one vessel to disk so live patches (orbit, IDENT, position fields) are reflected in the Vessels folder without waiting for <see cref="BackupVessels"/>.
        /// </summary>
        public static void PersistVesselToFile(Guid vesselId)
        {
            Vessel.Classes.Vessel vessel;
            string serialized;
            lock (VesselDataUpdater.GetVesselLock(vesselId))
            {
                if (!CurrentVessels.TryGetValue(vesselId, out vessel)) return;

                serialized = vessel.ToString();
            }

            PersistVesselSnapshot(vesselId, vessel, serialized);
        }

        internal static void PersistVesselSnapshot(Guid vesselId, Vessel.Classes.Vessel expectedVessel, string serialized)
        {
            if (string.IsNullOrEmpty(serialized))
                return;

            lock (BackupLock)
            {
                if (!CurrentVessels.TryGetValue(vesselId, out var current)
                    || !ReferenceEquals(current, expectedVessel)
                    || VesselContext.RemovedVessels.ContainsKey(vesselId))
                    return;

                FileHandler.WriteToFile(Path.Combine(VesselsPath, $"{vesselId}{VesselFileFormat}"), serialized);
            }
        }
    }
}
