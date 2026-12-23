using HarmonyLib;
using LmpClient.Events;
using LmpClient.Extensions;
using LmpClient.Systems.VesselFlightStateSys;
using LmpClient.Systems.VesselPositionSys;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using System;
using UnityEngine;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to trigger an event when coupling a part
    /// </summary>
    [HarmonyPatch(typeof(Part))]
    [HarmonyPatch("Couple")]
    public class Part_Couple
    {
        [HarmonyPrefix]
        private static bool PrefixCouple(Part __instance, Part tgtPart, ref Guid __state)
        {
            if (VesselCommon.IsSpectating) return false;

            __state = __instance.vessel.id;
            PartEvent.onPartCoupling.Fire(__instance, tgtPart);

            PrepareCrossPlayerCouple(__instance, tgtPart);

            return true;
        }

        [HarmonyPostfix]
        private static void PostfixCouple(Part __instance, Part tgtPart, ref Guid __state)
        {
            if (VesselCommon.IsSpectating) return;

            PartEvent.onPartCoupled.Fire(__instance, tgtPart, __state);

            if (MainSystem.NetworkState >= ClientState.Connected && __state != Guid.Empty)
            {
                VesselPositionSystem.Singleton.RemoveVessel(__state);
                VesselFlightStateSystem.Singleton.RemoveVessel(__state);
            }
        }

        private static void PrepareCrossPlayerCouple(Part weakPart, Part dominantPart)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return;

            var weakVessel = weakPart != null ? weakPart.vessel : null;
            var dominantVessel = dominantPart != null ? dominantPart.vessel : null;
            if (weakVessel == null || dominantVessel == null || weakVessel == dominantVessel) return;
            if (!weakVessel.IsImmortal() && !dominantVessel.IsImmortal()) return;

            weakVessel.ClearAccumulatedForcesAndTorque();
            dominantVessel.ClearAccumulatedForcesAndTorque();

            if (weakVessel.packed || dominantVessel.packed || weakVessel.parts == null || dominantVessel.parts == null) return;

            double domMass = 0;
            var domCoMSum = Vector3.zero;
            var domVelSum = Vector3.zero;
            var domWorldAngVelSum = Vector3.zero;

            for (var i = 0; i < dominantVessel.parts.Count; i++)
            {
                var part = dominantVessel.parts[i];
                if (part == null || part.rb == null || part.State == PartStates.DEAD) continue;

                double m = part.rb.mass;
                if (m <= 0) continue;

                domCoMSum += part.rb.worldCenterOfMass * (float)m;
                domVelSum += part.rb.velocity * (float)m;
                domWorldAngVelSum += part.rb.angularVelocity * (float)m;
                domMass += m;
            }

            var domCoM = Vector3.zero;
            var domVel = Vector3.zero;
            var domWorldAngVel = Vector3.zero;
            if (domMass > 0)
            {
                var totalMass = (float)domMass;
                domCoM = domCoMSum / totalMass;
                domVel = domVelSum / totalMass;
                domWorldAngVel = domWorldAngVelSum / totalMass;
            }
            else if (dominantPart.rb != null)
            {
                domCoM = dominantPart.rb.worldCenterOfMass;
                domVel = dominantPart.rb.velocity;
                domWorldAngVel = dominantPart.rb.angularVelocity;
            }

            for (var i = 0; i < weakVessel.parts.Count; i++)
            {
                var part = weakVessel.parts[i];
                if (part == null || part.rb == null || part.State == PartStates.DEAD) continue;

                part.rb.rotation = part.partTransform.rotation;
                if (part.physicalSignificance == Part.PhysicalSignificance.FULL)
                    part.rb.position = part.partTransform.position;
            }

            Physics.SyncTransforms();

            for (var i = 0; i < weakVessel.parts.Count; i++)
            {
                var part = weakVessel.parts[i];
                if (part == null || part.State == PartStates.DEAD) continue;

                if (part.rb != null)
                {
                    part.rb.velocity = domVel + Vector3.Cross(domWorldAngVel, part.rb.worldCenterOfMass - domCoM);
                    part.rb.angularVelocity = domWorldAngVel;
                }

                if (part.servoRb != null)
                {
                    part.servoRb.velocity = domVel + Vector3.Cross(domWorldAngVel, part.servoRb.worldCenterOfMass - domCoM);
                    part.servoRb.angularVelocity = domWorldAngVel;
                }
            }
        }
    }
}
