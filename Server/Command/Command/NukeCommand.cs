using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Server;
using Server.Command.Command.Base;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using Server.System;
using Server.System.Vessel.Classes;
using System;

namespace Server.Command.Command
{
    public class NukeCommand : SimpleCommand
    {
        private static long _lastNukeTime;

        public static void CheckTimer()
        {
            //0 or less is disabled.
            if (GeneralSettings.SettingsStore.AutoNuke > 0 &&
                 ServerContext.ServerClock.ElapsedMilliseconds - _lastNukeTime >
                 TimeSpan.FromMinutes(GeneralSettings.SettingsStore.AutoNuke).TotalMilliseconds)
            {
                _lastNukeTime = ServerContext.ServerClock.ElapsedMilliseconds;
                RunNuke();
            }
        }

        public override bool Execute(string commandArgs)
        {
            RunNuke();
            return true;
        }

        internal static bool ShouldNukeVessel(Vessel vessel)
        {
            var landed = vessel?.Fields.GetSingle("landed")?.Value;
            if (!string.Equals(landed, "true", StringComparison.OrdinalIgnoreCase))
                return false;

            var landedAt = vessel.Fields.GetSingle("landedAt")?.Value;
            if (string.IsNullOrEmpty(landedAt))
                return false;

            return landedAt.IndexOf("ksc", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   landedAt.IndexOf("runway", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   landedAt.IndexOf("launchpad", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void RunNuke()
        {
            var removalCount = 0;

            var vesselList = VesselStoreSystem.CurrentVessels.ToArray();
            foreach (var vesselKeyVal in vesselList)
            {
                if (ShouldNukeVessel(vesselKeyVal.Value))
                {
                    LunaLog.Normal($"Removing vessel: {vesselKeyVal.Key} from KSC");

                    VesselContext.RemovedVessels.TryAdd(vesselKeyVal.Key, 0);
                    VesselStoreSystem.RemoveVessel(vesselKeyVal.Key);

                    //Send a vessel remove message
                    var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselRemoveMsgData>();
                    msgData.VesselId = vesselKeyVal.Key;
                    msgData.AddToKillList = true;
                    msgData.Reason = "Nuked at KSC";

                    MessageQueuer.SendToAllClients<VesselSrvMsg>(msgData);

                    removalCount++;
                }
            }

            if (removalCount > 0)
                LunaLog.Normal($"Nuked {removalCount} vessels around the KSC");
        }
    }
}
