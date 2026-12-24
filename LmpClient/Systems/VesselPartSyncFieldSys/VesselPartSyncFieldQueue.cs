using System;
using LmpClient.Base;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Vessel;
using UnityEngine;

namespace LmpClient.Systems.VesselPartSyncFieldSys
{
    public class VesselPartSyncFieldQueue : CachedConcurrentQueue<VesselPartSyncField, VesselPartSyncFieldMsgData>
    {
        protected override void AssignFromMessage(VesselPartSyncField value, VesselPartSyncFieldMsgData msgData)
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
                case PartSyncFieldType.Short:
                    value.ShortValue = msgData.ShortValue;
                    break;
                case PartSyncFieldType.UShort:
                    value.UShortValue = msgData.UShortValue;
                    break;
                case PartSyncFieldType.Integer:
                    value.IntValue = msgData.IntValue;
                    break;
                case PartSyncFieldType.UInteger:
                    value.UIntValue = msgData.UIntValue;
                    break;
                case PartSyncFieldType.Float:
                    value.FloatValue = msgData.FloatValue;
                    break;
                case PartSyncFieldType.Long:
                    value.LongValue = msgData.LongValue;
                    break;
                case PartSyncFieldType.ULong:
                    value.ULongValue = msgData.ULongValue;
                    break;
                case PartSyncFieldType.Double:
                    value.DoubleValue = msgData.DoubleValue;
                    break;
                case PartSyncFieldType.Vector2:
                    value.Vector2Value = new Vector2(msgData.VectorValue[0], msgData.VectorValue[1]);
                    break;
                case PartSyncFieldType.Vector3:
                    value.Vector3Value = new Vector3(msgData.VectorValue[0], msgData.VectorValue[1], msgData.VectorValue[2]);
                    break;
                case PartSyncFieldType.Quaternion:
                    value.QuaternionValue = new Quaternion(msgData.QuaternionValue[0], msgData.QuaternionValue[1], msgData.QuaternionValue[2], msgData.QuaternionValue[3]);
                    break;
                case PartSyncFieldType.Object:
                case PartSyncFieldType.String:
                    value.StrValue = msgData.StrValue != null ? (string)msgData.StrValue.Clone() : string.Empty;
                    break;
                case PartSyncFieldType.Enum:
                    value.IntValue = msgData.IntValue;
                    value.StrValue = msgData.StrValue != null ? (string)msgData.StrValue.Clone() : string.Empty;
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
    }
}
