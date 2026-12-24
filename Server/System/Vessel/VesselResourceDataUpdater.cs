using LmpCommon.Message.Data.Vessel;
using System;
using System.Collections.Concurrent;
using System.Globalization;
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
        /// <summary>
        /// Update the vessel files with resource data max at a 2,5 seconds interval
        /// </summary>
        private const int FileResourcesUpdateIntervalMs = 2500;

        /// <summary>
        /// Avoid updating the vessel files so often as otherwise the server will lag a lot!
        /// </summary>
        private static readonly ConcurrentDictionary<Guid, DateTime> LastResourcesUpdateDictionary = new ConcurrentDictionary<Guid, DateTime>();


        /// <summary>
        /// We received a resource information from a player
        /// Then we rewrite the vesselproto with that last information so players that connect later received an update vesselproto
        /// </summary>
        public static void WriteResourceDataToFile(VesselBaseMsgData message)
        {
            if (!(message is VesselResourceMsgData msgData)) return;
            if (VesselContext.RemovedVessels.ContainsKey(msgData.VesselId)) return;

            var vesselId = msgData.VesselId;
            if (!LastResourcesUpdateDictionary.TryGetValue(vesselId, out var lastUpdated) || (DateTime.Now - lastUpdated).TotalMilliseconds > FileResourcesUpdateIntervalMs)
            {
                LastResourcesUpdateDictionary.AddOrUpdate(vesselId, DateTime.Now, (key, existingVal) => DateTime.Now);

                // Snapshot only the active 0..ResourcesCount slice synchronously before returning,
                // because msgData.Resources is a pooled array that may hold stale entries beyond ResourcesCount
                // and may be recycled concurrently by the relay/network send path.
                var count = msgData.Resources == null ? 0 : Math.Min(Math.Max(0, msgData.ResourcesCount), msgData.Resources.Length);
                if (count == 0) return;

                var snapshot = new VesselResourceInfo[count];
                for (var i = 0; i < count; i++)
                {
                    if (msgData.Resources[i] != null)
                        snapshot[i] = new VesselResourceInfo(msgData.Resources[i]);
                }

                _ = RunTrackedAsync(() =>
                {
                    var updated = false;
                    lock (GetVesselLock(vesselId))
                    {
                        if (!VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel)) return;

                        for (var i = 0; i < snapshot.Length; i++)
                        {
                            var resource = snapshot[i];
                            if (resource == null || string.IsNullOrEmpty(resource.ResourceName)) continue;

                            var part = vessel.GetPart(resource.PartFlightId);
                            if (part != null)
                            {
                                var resourceNode = part.Resources.GetSingle(resource.ResourceName)?.Value;
                                if (resourceNode != null)
                                {
                                    resourceNode.UpdateValue("amount", resource.Amount.ToString(CultureInfo.InvariantCulture));
                                    resourceNode.UpdateValue("flowState", resource.FlowState.ToString(CultureInfo.InvariantCulture));
                                    updated = true;
                                }
                            }
                        }
                    }

                    if (updated)
                        BackupSystem.MarkDirty();
                }, $"VesselResourceDataUpdater({vesselId})");
            }
        }
    }
}
