using LunaConfigNode.CfgNode;
using Server.Log;
using Server.Settings.Structures;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System.Vessel
{
    /// <summary>
    /// We try to avoid working with protovessels as much as possible as they can be huge files.
    /// This class patches the vessel file with the information messages we receive about a position and other vessel properties.
    /// This way we send the whole vessel definition only when there are parts that have changed 
    /// </summary>
    public partial class VesselDataUpdater
    {
        #region Semaphore

        /// <summary>
        /// To not overwrite our own data we use a lock
        /// </summary>
        private static readonly ConcurrentDictionary<Guid, object> Semaphore = new ConcurrentDictionary<Guid, object>();

        private static readonly ConcurrentDictionary<Task, byte> PendingTasks = new ConcurrentDictionary<Task, byte>();

        #endregion

        internal static object GetVesselLock(Guid vesselId) => Semaphore.GetOrAdd(vesselId, _ => new object());

        internal static Task RunTrackedAsync(Action action, string operationName)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            PendingTasks.TryAdd(tcs.Task, 0);
            _ = Task.Run(() =>
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error in {operationName}: {e}");
                }
                finally
                {
                    PendingTasks.TryRemove(tcs.Task, out _);
                    tcs.TrySetResult(true);
                }
            });

            return tcs.Task;
        }

        public static async Task WaitForPendingUpdatesAsync(TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (!PendingTasks.IsEmpty)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    break;

                var pending = PendingTasks.Keys.ToArray();
                if (pending.Length == 0)
                    break;

                await Task.WhenAny(Task.WhenAll(pending), Task.Delay(remaining)).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Sets ORBIT IDENT from the reference body name when provided (e.g. from position or update messages).
        /// </summary>
        internal static void ApplyOrbitIdent(Classes.Vessel vessel, string bodyName)
        {
            if (string.IsNullOrEmpty(bodyName)) return;

            if (vessel.Orbit.Exists("IDENT"))
                vessel.Orbit.Update("IDENT", bodyName);
            else
                vessel.Orbit.Add(new CfgNodeValue<string, string>("IDENT", bodyName));
        }

        /// <summary>
        /// Raw updates a vessel in the dictionary and takes care of the locking in case we received another vessel message type
        /// </summary>
        public static void RawConfigNodeInsertOrUpdate(Guid vesselId, string vesselDataInConfigNodeFormat)
        {
            _ = RunTrackedAsync(() =>
            {
                // The insert is scheduled asynchronously, so a VesselRemove for the same vessel may arrive
                // while this task is queued. Re-check the kill list before touching the store so a delayed
                // insert cannot resurrect a vessel that has since been removed (e.g. revert-to-editor).
                if (VesselContext.RemovedVessels.ContainsKey(vesselId)) return;

                var vessel = new Classes.Vessel(vesselDataInConfigNodeFormat);
                if (GeneralSettings.SettingsStore.ModControl && ModFileSystem.ModControl?.AllowedParts != null)
                {
                    var hasBannedPart = vessel.Parts.GetAllValues()
                        .Select(p => p.Fields.GetSingle("name")?.Value)
                        .Any(partName => !ModFileSystem.IsPartAllowed(partName));
                    if (hasBannedPart)
                    {
                        LunaLog.Warning($"Received a vessel with BANNED parts! {vesselId}");
                        return;
                    }
                }

                string serialized;
                lock (GetVesselLock(vesselId))
                {
                    // Re-check under the per-vessel lock to close the race against HandleVesselRemove,
                    // which now publishes to RemovedVessels before clearing the store entry.
                    if (VesselContext.RemovedVessels.ContainsKey(vesselId)) return;

                    VesselStoreSystem.CurrentVessels.AddOrUpdate(vesselId, vessel, (key, existingVal) => vessel);
                    serialized = vessel.ToString();
                }

                VesselStoreSystem.PersistVesselSnapshot(vesselId, vessel, serialized);
                BackupSystem.MarkDirty();
            }, $"RawConfigNodeInsertOrUpdate({vesselId})");
        }
    }
}
