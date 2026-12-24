using LmpClient.Base;
using LmpCommon.Message.Data.Vessel;

namespace LmpClient.Systems.VesselPartSyncCallSys
{
    public class VesselPartSyncCallQueue : CachedConcurrentQueue<VesselPartSyncCall, VesselPartSyncCallMsgData>
    {
        protected override void AssignFromMessage(VesselPartSyncCall value, VesselPartSyncCallMsgData msgData)
        {
            value.GameTime = msgData.GameTime;
            value.VesselId = msgData.VesselId;

            value.PartFlightId = msgData.PartFlightId;

            value.ModuleName = msgData.ModuleName != null ? (string)msgData.ModuleName.Clone() : string.Empty;
            value.ModuleIndex = msgData.ModuleIndex;
            value.MethodName = msgData.MethodName != null ? (string)msgData.MethodName.Clone() : string.Empty;
        }
    }
}
