using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.TimeSync;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using System.Collections.Generic;

namespace LmpClient.Systems.VesselResourceSys
{
    public class VesselResourceMessageSender : SubSystem<VesselResourceSystem>, IMessageSender
    {
        private static readonly List<VesselResourceInfo> Resources = new List<VesselResourceInfo>();

        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<VesselCliMsg>(msg));
        }

        public void SendVesselResources(Vessel vessel)
        {
            if (vessel == null) return;

            var resourceCount = 0;

            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<VesselResourceMsgData>();
            msgData.GameTime = TimeSyncSystem.UniversalTime;
            msgData.VesselId = vessel.id;

            // Prefer live Part.Resources on loaded vessels so mods that dynamically add/replace tank resources
            // in flight or on spawn (RealFuels ModuleFuelTanks, ROTanks, CryoTanks, B9PartSwitch) stay in sync
            // even when vessel.protoVessel holds a stale snapshot.
            if (vessel.loaded && vessel.parts != null && vessel.parts.Count > 0)
            {
                for (var i = 0; i < vessel.parts.Count; i++)
                {
                    var part = vessel.parts[i];
                    if (part == null || part.Resources == null) continue;

                    for (var j = 0; j < part.Resources.Count; j++)
                    {
                        var resource = part.Resources[j];
                        if (resource == null || string.IsNullOrEmpty(resource.resourceName)) continue;

                        AddOrUpdateCachedResource(ref resourceCount, part.flightID, resource.resourceName, resource.amount, resource.flowState);
                    }
                }
            }
            else if (vessel.protoVessel?.protoPartSnapshots != null)
            {
                for (var i = 0; i < vessel.protoVessel.protoPartSnapshots.Count; i++)
                {
                    var partSnapshot = vessel.protoVessel.protoPartSnapshots[i];
                    if (partSnapshot?.resources == null) continue;

                    for (var j = 0; j < partSnapshot.resources.Count; j++)
                    {
                        var resource = partSnapshot.resources[j]?.resourceRef;
                        if (resource == null || string.IsNullOrEmpty(resource.resourceName)) continue;

                        AddOrUpdateCachedResource(ref resourceCount, partSnapshot.flightID, resource.resourceName, resource.amount, resource.flowState);
                    }
                }
            }

            msgData.ResourcesCount = resourceCount;

            if (msgData.Resources.Length < resourceCount)
            {
                msgData.Resources = new VesselResourceInfo[resourceCount];
            }

            for (var i = 0; i < resourceCount; i++)
            {
                if (msgData.Resources[i] == null)
                    msgData.Resources[i] = new VesselResourceInfo(Resources[i]);
                else
                    msgData.Resources[i].CopyFrom(Resources[i]);
            }

            SendMessage(msgData);
        }

        private static void AddOrUpdateCachedResource(ref int resourceCount, uint partFlightId, string resourceName, double amount, bool flowState)
        {
            if (Resources.Count > resourceCount)
            {
                Resources[resourceCount].ResourceName = resourceName;
                Resources[resourceCount].PartFlightId = partFlightId;
                Resources[resourceCount].Amount = amount;
                Resources[resourceCount].FlowState = flowState;
            }
            else
            {
                Resources.Add(new VesselResourceInfo
                {
                    ResourceName = resourceName,
                    PartFlightId = partFlightId,
                    Amount = amount,
                    FlowState = flowState
                });
            }

            resourceCount++;
        }
    }
}
