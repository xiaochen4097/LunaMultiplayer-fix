using HarmonyLib;
using LmpClient.Systems.Warp;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to deny the "Warp Here" map action and any other automatic warp if needed.
    /// </summary>
    [HarmonyPatch(typeof(TimeWarp))]
    [HarmonyPatch("WarpTo")]
    [HarmonyPatch(new[] { typeof(double), typeof(double), typeof(double) })]
    public class TimeWarp_WarpTo
    {
        [HarmonyPrefix]
        private static bool PrefixWarpTo()
        {
            if (MainSystem.NetworkState < ClientState.Connected) return true;

            return WarpSystem.Singleton.WarpValidation();
        }
    }
}
