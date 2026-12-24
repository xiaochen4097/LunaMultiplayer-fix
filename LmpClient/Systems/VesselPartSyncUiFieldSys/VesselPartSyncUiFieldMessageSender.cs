using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.TimeSync;
using LmpCommon.Enums;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;

namespace LmpClient.Systems.VesselPartSyncUiFieldSys
{
    public class VesselPartSyncUiFieldMessageSender : SubSystem<VesselPartSyncUiFieldSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<VesselCliMsg>(msg));
        }

        public void SendVesselPartSyncUiFieldBoolMsg(Vessel vessel, Part part, string moduleName, string field, bool value, ushort moduleIndex = 0)
        {
            var msgData = GetBaseMsg(vessel, part, moduleName, moduleIndex, field);
            msgData.FieldType = PartSyncFieldType.Boolean;
            msgData.BoolValue = value;

            SendMessage(msgData);
        }

        public void SendVesselPartSyncUiFieldIntMsg(Vessel vessel, Part part, string moduleName, string field, int value, ushort moduleIndex = 0)
        {
            var msgData = GetBaseMsg(vessel, part, moduleName, moduleIndex, field);
            msgData.FieldType = PartSyncFieldType.Integer;
            msgData.IntValue = value;

            SendMessage(msgData);
        }

        public void SendVesselPartSyncUiFieldFloatMsg(Vessel vessel, Part part, string moduleName, string field, float value, ushort moduleIndex = 0)
        {
            var msgData = GetBaseMsg(vessel, part, moduleName, moduleIndex, field);
            msgData.FieldType = PartSyncFieldType.Float;
            msgData.FloatValue = value;

            SendMessage(msgData);
        }

        public void SendVesselPartSyncUiFieldStringMsg(Vessel vessel, Part part, string moduleName, string field, string value, ushort moduleIndex = 0)
        {
            var msgData = GetBaseMsg(vessel, part, moduleName, moduleIndex, field);
            msgData.FieldType = PartSyncFieldType.String;
            msgData.StrValue = value ?? string.Empty;

            SendMessage(msgData);
        }

        private static VesselPartSyncUiFieldMsgData GetBaseMsg(Vessel vessel, Part part, string moduleName, ushort moduleIndex, string field)
        {
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<VesselPartSyncUiFieldMsgData>();
            msgData.GameTime = TimeSyncSystem.UniversalTime;
            msgData.VesselId = vessel.id;
            msgData.PartFlightId = part.flightID;
            msgData.ModuleName = moduleName;
            msgData.ModuleIndex = moduleIndex;
            msgData.FieldName = field;

            return msgData;
        }
    }
}
