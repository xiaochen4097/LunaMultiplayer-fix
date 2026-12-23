using Contracts;
using HarmonyLib;
using LmpClient.Systems.ShareContracts;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// Prevents a second contract pre-built vessel from being spawned locally while contracts
    /// received from another player are being applied with events ignored.
    /// </summary>
    [HarmonyPatch(typeof(ContractSystem))]
    [HarmonyPatch("SpawnPreBuiltShip")]
    public class ContractSystem_SpawnPreBuiltShip
    {
        [HarmonyPrefix]
        private static bool PrefixSpawnPreBuiltShip()
        {
            if (MainSystem.NetworkState < ClientState.Connected) return true;

            if (ShareContractsSystem.Singleton != null && ShareContractsSystem.Singleton.IgnoreEvents)
            {
                LunaLog.Log("[ContractSystem_SpawnPreBuiltShip]: Ignoring pre-built ship spawn while contract events are ignored.");
                return false;
            }

            return true;
        }
    }
}
