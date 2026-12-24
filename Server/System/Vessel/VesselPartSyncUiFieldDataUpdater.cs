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
        public static void WritePartSyncUiFieldDataToFile(VesselBaseMsgData message)
        {
            if (!(message is VesselPartSyncUiFieldMsgData msgData)) return;
            if (VesselContext.RemovedVessels.ContainsKey(msgData.VesselId)) return;

            var vesselId = msgData.VesselId;
            var partFlightId = msgData.PartFlightId;
            var moduleName = msgData.ModuleName;
            var moduleIndex = msgData.ModuleIndex;
            var fieldName = msgData.FieldName;
            var fieldType = msgData.FieldType;
            var boolValue = msgData.BoolValue;
            var intValue = msgData.IntValue;
            var floatValue = msgData.FloatValue;
            var strValue = msgData.StrValue;

            //Sync part changes ALWAYS and ignore the rate they arrive
            _ = RunTrackedAsync(() =>
            {
                var updated = false;
                lock (GetVesselLock(vesselId))
                {
                    if (!VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel)) return;

                    updated = UpdateProtoVesselFileWithNewPartSyncUiFieldData(vessel, partFlightId, moduleName, moduleIndex,
                        fieldName, fieldType, boolValue, intValue, floatValue, strValue);
                }

                if (updated)
                    BackupSystem.MarkDirty();
            }, $"VesselPartSyncUiFieldDataUpdater({vesselId})");
        }

        /// <summary>
        /// Updates the proto vessel with the values we received about a part module change
        /// </summary>
        private static bool UpdateProtoVesselFileWithNewPartSyncUiFieldData(Classes.Vessel vessel, uint partFlightId, string moduleName,
            ushort moduleIndex, string fieldName, PartSyncFieldType fieldType, bool boolValue, int intValue, float floatValue, string strValue)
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
                case PartSyncFieldType.Integer:
                    module.UpdateValue(fieldName, intValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.Float:
                    module.UpdateValue(fieldName, floatValue.ToString(CultureInfo.InvariantCulture));
                    break;
                case PartSyncFieldType.String:
                    module.UpdateValue(fieldName, strValue ?? string.Empty);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }

            return true;
        }
    }
}
