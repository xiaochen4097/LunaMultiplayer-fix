using HarmonyLib;
using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// KSP sets the kerbal roster status to Missing before assigning UTaR inside SetTimeForRespawn,
    /// which triggers the status-change event and sends a kerbal update with ToD = 0.
    /// This postfix re-sends the kerbal once UTaR has been correctly assigned.
    /// </summary>
    [HarmonyPatch(typeof(ProtoCrewMember))]
    [HarmonyPatch("SetTimeForRespawn")]
    [HarmonyPatch(new[] { typeof(double) })]
    public class ProtoCrewMember_SetTimeForRespawn
    {
        [HarmonyPostfix]
        private static void PostfixSetTimeForRespawn(ProtoCrewMember __instance)
        {
            if (__instance == null) return;
            if (MainSystem.NetworkState < ClientState.Running) return;
            if (HighLogic.LoadedScene < GameScenes.SPACECENTER) return;
            if (KerbalSystem.Singleton == null || !KerbalSystem.Singleton.Enabled) return;
            if (VesselCommon.IsSpectating) return;
            if (LockSystem.LockQuery.KerbalLockExists(__instance.name) &&
                !LockSystem.LockQuery.KerbalLockBelongsToPlayer(__instance.name, SettingsSystem.CurrentSettings.PlayerName))
                return;

            KerbalSystem.Singleton.MessageSender.SendKerbal(__instance);
        }
    }
}
