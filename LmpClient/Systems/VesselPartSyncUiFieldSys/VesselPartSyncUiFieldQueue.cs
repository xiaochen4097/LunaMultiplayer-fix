using System;
using LmpClient.Base;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Vessel;

namespace LmpClient.Systems.VesselPartSyncUiFieldSys
{
    public class VesselPartSyncUiFieldQueue : CachedConcurrentQueue<VesselPartSyncUiField, VesselPartSyncUiFieldMsgData>
    {
        protected override void AssignFromMessage(VesselPartSyncUiField value, VesselPartSyncUiFieldMsgData msgData)
        {
            value.GameTime = msgData.GameTime;
            value.VesselId = msgData.VesselId;

            value.PartFlightId = msgData.PartFlightId;
            value.ModuleName = msgData.ModuleName != null ? (string)msgData.ModuleName.Clone() : string.Empty;
            value.ModuleIndex = msgData.ModuleIndex;
            value.FieldName = msgData.FieldName != null ? (string)msgData.FieldName.Clone() : string.Empty;

            value.FieldType = msgData.FieldType;

            switch (value.FieldType)
            {
                case PartSyncFieldType.Boolean:
                    value.BoolValue = msgData.BoolValue;
                    break;
                case PartSyncFieldType.Integer:
                    value.IntValue = msgData.IntValue;
                    break;
                case PartSyncFieldType.Float:
                    value.FloatValue = msgData.FloatValue;
                    break;
                case PartSyncFieldType.String:
                    value.StrValue = msgData.StrValue != null ? (string)msgData.StrValue.Clone() : string.Empty;
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
    }
}
