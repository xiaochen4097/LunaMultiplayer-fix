using HarmonyLib;
using LmpClient.Events;
using LmpClient.Extensions;
using LmpClient.VesselUtilities;
using System;

namespace LmpClient.Systems.VesselPartSyncCallSys
{
    /// <summary>
    /// Class that maps a message class to a system class. This way we avoid the message caching issues
    /// </summary>
    public class VesselPartSyncCall
    {
        #region Fields and Properties

        public double GameTime;
        public Guid VesselId;

        public uint PartFlightId;
        public string ModuleName;
        public ushort ModuleIndex;
        public string MethodName;

        #endregion

        public void ProcessPartMethodCallSync()
        {
            var vessel = FlightGlobals.FindVessel(VesselId);
            if (vessel == null || !vessel.loaded) return;

            if (!VesselCommon.DoVesselChecks(VesselId))
                return;

            var part = vessel.protoVessel.GetProtoPart(PartFlightId);
            if (part != null)
            {
                var module = part.FindProtoPartModuleInProtoPart(ModuleName, ModuleIndex);
                if (module != null && module.moduleRef != null)
                {
                    try
                    {
                        // Prefer KSP's BaseEvent lookup first so [KSPEvent(name = "...")] aliases whose event name
                        // differs from the C# method name (e.g. ProceduralFairingDecoupler "Jettison" -> OnJettisonFairing)
                        // dispatch reliably.
                        var baseEvent = module.moduleRef.Events?[MethodName];
                        if (baseEvent != null)
                        {
                            baseEvent.Invoke();
                        }
                        else
                        {
                            var method = module.moduleRef.GetType().GetMethod(MethodName, AccessTools.all, null, Type.EmptyTypes, null);
                            method?.Invoke(module.moduleRef, null);
                        }

                        PartModuleEvent.onPartModuleMethodProcessed.Fire(module, MethodName);
                    }
                    catch (Exception e)
                    {
                        LunaLog.LogWarning($"[LMP]: Failed to invoke synced method '{MethodName}' on {ModuleName}#{ModuleIndex} (part {PartFlightId}): {e.Message}");
                    }
                }
            }
        }
    }
}
