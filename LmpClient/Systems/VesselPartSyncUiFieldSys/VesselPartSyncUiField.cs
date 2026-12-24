using LmpClient.Events;
using LmpClient.Extensions;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using System;

namespace LmpClient.Systems.VesselPartSyncUiFieldSys
{
    /// <summary>
    /// Class that maps a message class to a system class. This way we avoid the message caching issues
    /// </summary>
    public class VesselPartSyncUiField
    {
        #region Fields and Properties

        public double GameTime;
        public Guid VesselId;

        public uint PartFlightId;
        public string ModuleName;
        public ushort ModuleIndex;
        public string FieldName;

        public PartSyncFieldType FieldType;

        public bool BoolValue;
        public int IntValue;
        public float FloatValue;
        public string StrValue;

        #endregion

        public void ProcessPartMethodSync()
        {
            var vessel = FlightGlobals.FindVessel(VesselId);
            if (vessel == null) return;

            if (!VesselCommon.DoVesselChecks(VesselId))
                return;

            var part = vessel.protoVessel.GetProtoPart(PartFlightId);
            if (part != null)
            {
                var module = part.FindProtoPartModuleInProtoPart(ModuleName, ModuleIndex);
                if (module != null)
                {
                    try
                    {
                        switch (FieldType)
                        {
                            case PartSyncFieldType.Boolean:
                                module.moduleValues.SetValue(FieldName, BoolValue);
                                TrySetLiveField(module, FieldName, BoolValue);
                                PartModuleEvent.onPartModuleBoolFieldProcessed.Fire(module, FieldName, BoolValue);
                                break;
                            case PartSyncFieldType.Integer:
                                module.moduleValues.SetValue(FieldName, IntValue);
                                TrySetLiveField(module, FieldName, IntValue);
                                PartModuleEvent.onPartModuleIntFieldProcessed.Fire(module, FieldName, IntValue);
                                break;
                            case PartSyncFieldType.Float:
                                module.moduleValues.SetValue(FieldName, FloatValue);
                                TrySetLiveField(module, FieldName, FloatValue);
                                PartModuleEvent.onPartModuleFloatFieldProcessed.Fire(module, FieldName, FloatValue);
                                break;
                            case PartSyncFieldType.String:
                                var strVal = StrValue ?? string.Empty;
                                module.moduleValues.SetValue(FieldName, strVal);
                                TrySetLiveField(module, FieldName, strVal);
                                PartModuleEvent.onPartModuleStringFieldProcessed.Fire(module, FieldName, strVal);
                                break;
                            default:
                                throw new ArgumentOutOfRangeException();
                        }
                    }
                    catch (Exception e)
                    {
                        LunaLog.LogWarning($"[LMP]: Failed to apply synced UI field '{FieldName}' on {ModuleName}#{ModuleIndex} (part {PartFlightId}): {e.Message}");
                    }
                }
            }
        }

        private static void TrySetLiveField(ProtoPartModuleSnapshot module, string fieldName, object value)
        {
            var liveModule = module?.moduleRef;
            if (liveModule == null || liveModule.Fields == null) return;

            var field = liveModule.Fields[fieldName];
            if (field != null)
                field.SetValue(value, liveModule);
        }
    }
}
