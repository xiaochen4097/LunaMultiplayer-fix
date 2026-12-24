using LmpCommon.Enums;
using LmpCommon.Message.Data.Vessel;
using System;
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
        /// We received a part module change from a player
        /// Then we rewrite the vesselproto with that last information so players that connect later receive an updated vesselproto
        /// </summary>
        public static void WritePartSyncFieldDataToFile(VesselBaseMsgData message)
        {
            if (!(message is VesselPartSyncFieldMsgData msgData)) return;
            if (VesselContext.RemovedVessels.ContainsKey(msgData.VesselId)) return;

            var vesselId = msgData.VesselId;
            var partFlightId = msgData.PartFlightId;
            var moduleName = msgData.ModuleName;
            var moduleIndex = msgData.ModuleIndex;
            var fieldName = msgData.FieldName;
            var fieldType = msgData.FieldType;
            var boolValue = msgData.BoolValue;
            var shortValue = msgData.ShortValue;
            var uShortValue = msgData.UShortValue;
            var intValue = msgData.IntValue;
            var uIntValue = msgData.UIntValue;
            var floatValue = msgData.FloatValue;
            var longValue = msgData.LongValue;
            var uLongValue = msgData.ULongValue;
            var doubleValue = msgData.DoubleValue;
            var strValue = msgData.StrValue;
            var vectorValue = msgData.VectorValue != null ? (float[])msgData.VectorValue.Clone() : new float[3];
            var quaternionValue = msgData.QuaternionValue != null ? (float[])msgData.QuaternionValue.Clone() : new float[4];

            //Sync part changes ALWAYS and ignore the rate they arrive
            _ = RunTrackedAsync(() =>
            {
                var updated = false;
                lock (GetVesselLock(vesselId))
                {
                    if (!VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel)) return;

                    updated = UpdateProtoVesselFileWithNewPartSyncFieldData(vessel, partFlightId, moduleName, moduleIndex, fieldName, fieldType,
                        boolValue, shortValue, uShortValue, intValue, uIntValue, floatValue, longValue, uLongValue, doubleValue, strValue, vectorValue, quaternionValue);
                }

                if (updated)
                    BackupSystem.MarkDirty();
            }, $"VesselPartSyncFieldDataUpdater({vesselId})");
        }

        /// <summary>
        /// Updates the proto vessel with the values we received about a part module change
        /// </summary>
        private static bool UpdateProtoVesselFileWithNewPartSyncFieldData(Classes.Vessel vessel, uint partFlightId, string moduleName, ushort moduleIndex,
            string fieldName, PartSyncFieldType fieldType, bool boolValue, short shortValue, ushort uShortValue, int intValue, uint uIntValue,
            float floatValue, long longValue, ulong uLongValue, double doubleValue, string strValue, float[] vectorValue, float[] quaternionValue)
        {
            var part = vessel.GetPart(partFlightId);
            if (part == null) return false;

            var module = part.GetModule(moduleName, moduleIndex);
            if (module == null) return false;

            switch (fieldType)
            {
                case PartSyncFieldType.Boolean:
                    module.UpdateValue(fieldName, boolValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.Short:
                    module.UpdateValue(fieldName, shortValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.UShort:
                    module.UpdateValue(fieldName, uShortValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.Integer:
                    module.UpdateValue(fieldName, intValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.UInteger:
                    module.UpdateValue(fieldName, uIntValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.Float:
                    module.UpdateValue(fieldName, floatValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.Long:
                    module.UpdateValue(fieldName, longValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.ULong:
                    module.UpdateValue(fieldName, uLongValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.Double:
                    module.UpdateValue(fieldName, doubleValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.Vector2:
                    module.UpdateValue(fieldName, $"{vectorValue[0].ToString(CultureInfo.InvariantCulture)}," +
                                            $"{vectorValue[1].ToString(CultureInfo.InvariantCulture)}");
                    break;
                case PartSyncFieldType.Vector3:
                    module.UpdateValue(fieldName, $"{vectorValue[0].ToString(CultureInfo.InvariantCulture)}," +
                                            $"{vectorValue[1].ToString(CultureInfo.InvariantCulture)}," +
                                            $"{vectorValue[2].ToString(CultureInfo.InvariantCulture)}");
                    break;
                case PartSyncFieldType.Quaternion:
                    module.UpdateValue(fieldName, $"{quaternionValue[0].ToString(CultureInfo.InvariantCulture)}," +
                                            $"{quaternionValue[1].ToString(CultureInfo.InvariantCulture)}," +
                                            $"{quaternionValue[2].ToString(CultureInfo.InvariantCulture)}," +
                                            $"{quaternionValue[3].ToString(CultureInfo.InvariantCulture)}");
                    break;
                case PartSyncFieldType.Object:
                case PartSyncFieldType.String:
                case PartSyncFieldType.Enum:
                    module.UpdateValue(fieldName, strValue ?? string.Empty);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }

            return true;
        }
    }
}
