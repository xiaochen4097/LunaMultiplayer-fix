using HarmonyLib;
using LmpClient.Extensions;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to suppress the docking node magnet force applied by an immortal remote
    /// vessel onto the local vessel during the acquire phase
    /// </summary>
    [HarmonyPatch(typeof(ModuleDockingNode))]
    [HarmonyPatch("SetupFSM")]
    public class ModuleDockingNode_SetupFSM
    {
        [HarmonyPostfix]
        private static void PostfixSetupFSM(ModuleDockingNode __instance)
        {
            if (__instance == null || __instance.st_acquire == null) return;

            var originalOnFixedUpdate = __instance.st_acquire.OnFixedUpdate;
            if (originalOnFixedUpdate == null) return;

            __instance.st_acquire.OnFixedUpdate = () =>
            {
                if (MainSystem.NetworkState >= ClientState.Connected)
                {
                    var baseVessel = __instance.vessel;
                    var otherNode = __instance.otherNode;
                    var otherVessel = otherNode != null ? otherNode.vessel : null;

                    if (baseVessel != null && otherVessel != null && baseVessel != otherVessel)
                    {
                        if (baseVessel.IsImmortal())
                        {
                            return;
                        }

                        if (otherVessel.IsImmortal())
                        {
                            originalOnFixedUpdate();
                            otherNode.part.ClearAccumulatedForcesAndTorque();
                            return;
                        }
                    }
                }

                originalOnFixedUpdate();
            };
        }
    }
}
