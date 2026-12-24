using LmpClient.Base;
using LmpClient.Extensions;
using LmpClient.ModuleStore;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Locks;
using System;

namespace LmpClient.Systems.VesselPartSyncUiFieldSys
{
    public class VesselPartSyncUiFieldEvents : SubSystem<VesselPartSyncUiFieldSystem>
    {
        private static bool CallIsValid(PartModule module)
        {
            if (module == null) return false;

            var vessel = module.vessel;
            if (vessel == null || !vessel.loaded || vessel.protoVessel == null)
                return false;

            var part = module.part;
            if (part == null)
                return false;

            //The vessel is immortal so we are sure that it's not ours
            if (vessel.IsImmortal())
                return false;

            return true;
        }

        public void LockAcquire(LockDefinition lockDef)
        {
            if (lockDef.Type == LockType.Control && lockDef.PlayerName == SettingsSystem.CurrentSettings.PlayerName)
            {
                var vessel = FlightGlobals.FindVessel(lockDef.VesselId) ?? FlightGlobals.ActiveVessel;
                SubscribeToFieldChanges(vessel);
            }
        }

        public void OnVesselChange(Vessel vessel)
        {
            if (vessel != null && !vessel.IsImmortal())
                SubscribeToFieldChanges(vessel);
        }

        public void OnVesselWasModified(Vessel vessel)
        {
            if (vessel != null && vessel == FlightGlobals.ActiveVessel && !vessel.IsImmortal())
                SubscribeToFieldChanges(vessel);
        }

        public void SubscribeToFieldChanges(Vessel vessel)
        {
            if (vessel == null || vessel.parts == null) return;

            for (var p = 0; p < vessel.parts.Count; p++)
            {
                var part = vessel.parts[p];
                if (part == null || part.Modules == null) continue;

                for (var m = 0; m < part.Modules.Count; m++)
                {
                    var module = part.Modules[m];
                    if (module == null || module.Fields == null) continue;

                    var isCustomizedModule = !string.IsNullOrEmpty(module.moduleName) &&
                                             FieldModuleStore.CustomizedModuleBehaviours.ContainsKey(module.moduleName);

                    for (var f = 0; f < module.Fields.Count; f++)
                    {
                        var field = module.Fields[f];
                        if (field == null || field.uiControlFlight == null) continue;
                        if (!isCustomizedModule && !field.isPersistant) continue;
                        if (!IsSupportedUiControl(field.uiControlFlight)) continue;

                        field.uiControlFlight.onFieldChanged -= OnFieldChanged;
                        field.uiControlFlight.onFieldChanged += OnFieldChanged;
                    }
                }
            }
        }

        private static bool IsSupportedUiControl(UI_Control uiControl)
        {
            return uiControl is UI_Toggle
                   || uiControl is UI_FloatRange
                   || uiControl is UI_FloatEdit
                   || uiControl is UI_Cycle
                   || uiControl is UI_ChooseOption;
        }

        private static void OnFieldChanged(BaseField baseField, object oldValue)
        {
            try
            {
                if (baseField == null) return;
                var partModule = baseField.host as PartModule;
                if (partModule == null || !CallIsValid(partModule)) return;

                var newValue = baseField.GetValue(baseField.host);
                if (Equals(newValue, oldValue)) return;

                var fieldType = baseField.FieldInfo != null ? baseField.FieldInfo.FieldType : newValue?.GetType();
                if (fieldType == null) return;

                var moduleIndex = partModule.part.GetModuleOccurrenceIndex(partModule);

                if (fieldType == typeof(bool) && newValue is bool boolVal)
                    System.MessageSender.SendVesselPartSyncUiFieldBoolMsg(partModule.vessel, partModule.part, partModule.moduleName, baseField.name, boolVal, moduleIndex);
                else if (fieldType == typeof(int) && newValue is int intVal)
                    System.MessageSender.SendVesselPartSyncUiFieldIntMsg(partModule.vessel, partModule.part, partModule.moduleName, baseField.name, intVal, moduleIndex);
                else if (fieldType == typeof(float) && newValue is float floatVal)
                    System.MessageSender.SendVesselPartSyncUiFieldFloatMsg(partModule.vessel, partModule.part, partModule.moduleName, baseField.name, floatVal, moduleIndex);
                else if (fieldType == typeof(string))
                    System.MessageSender.SendVesselPartSyncUiFieldStringMsg(partModule.vessel, partModule.part, partModule.moduleName, baseField.name, newValue as string ?? string.Empty, moduleIndex);
            }
            catch (Exception e)
            {
                LunaLog.LogWarning($"[LMP]: Failed to handle UI field change for '{baseField?.name}': {e.Message}");
            }
        }
    }
}
