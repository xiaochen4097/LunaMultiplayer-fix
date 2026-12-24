using System;
using System.Runtime.CompilerServices;

namespace LmpClient.Extensions
{
    public static class PartExtension
    {
        private sealed class OriginalPartTolerances
        {
            public double GTolerance;
            public double MaxPressure;
            public float CrashTolerance;
        }

        private static readonly ConditionalWeakTable<Part, OriginalPartTolerances> SavedTolerances =
            new ConditionalWeakTable<Part, OriginalPartTolerances>();

        /// <summary>
        /// Computes the 0-based occurrence index of <paramref name="target"/> among modules on <paramref name="part"/>
        /// sharing the same <see cref="PartModule.moduleName"/>. Using same-name occurrence index keeps multi-instance
        /// modules (e.g. multiple ModuleB9PartSwitch or ModuleAnimateGeneric) aligned even when peers have extra
        /// client-only PartModules of other types injected by ModuleManager.
        /// </summary>
        public static ushort GetModuleOccurrenceIndex(this Part part, PartModule target)
        {
            if (part == null || part.Modules == null || target == null)
                return 0;

            var matchIndex = 0;
            for (var i = 0; i < part.Modules.Count; i++)
            {
                var module = part.Modules[i];
                if (module == null) continue;

                if (ReferenceEquals(module, target))
                    return (ushort)Math.Min(matchIndex, ushort.MaxValue);

                if (string.Equals(module.moduleName, target.moduleName, StringComparison.Ordinal))
                    matchIndex++;
            }

            return 0;
        }

        /// <summary>
        /// Finds a module in a part without generating garbage. Returns null if not found
        /// </summary>
        public static PartModule FindModuleInPart(Part part, string moduleName)
        {
            if (part == null) return null;

            // ReSharper disable once LoopCanBeConvertedToQuery
            for (var i = 0; i < part.Modules.Count; i++)
            {
                if (part.Modules[i].moduleName == moduleName)
                    return part.Modules[i];
            }

            return null;
        }

        public static PartResource FindResource(this Part part, string resourceName)
        {
            if (part == null) return null;

            // ReSharper disable once LoopCanBeConvertedToQuery
            for (var i = 0; i < part.Resources.Count; i++)
            {
                if (part.Resources[i].resourceName == resourceName)
                    return part.Resources[i];
            }

            return null;
        }

        public static void AddCrew(this Part part, ProtoCrewMember crew)
        {
            part.protoModuleCrew.Add(crew);
            crew.RegisterExperienceTraits(part);
            if (!(part.internalModel != null) || !(part.internalModel.GetNextAvailableSeat() != null))
            {
                crew.seatIdx = -1;
                crew.seat = null;
            }
            else
            {
                part.internalModel.SitKerbalAt(crew, part.internalModel.GetNextAvailableSeat());
            }
            if (part.vessel != null)
            {
                part.vessel.CrewListSetDirty();
            }
        }

        public static void RemoveCrew(this Part part, ProtoCrewMember crew)
        {
            part.RemoveCrewmember(crew);
            part.protoModuleCrew.Remove(crew);
            if (part.internalModel != null)
            {
                part.internalModel.UnseatKerbal(crew);
            }
        }

        /// <summary>
        /// Clears accumulated FlightIntegrator forces and torques on this part (and its RigidBodyPart if distinct).
        /// Required for remote/immortal vessels whose FlightIntegrator is disabled so buffered forces/torques
        /// do not accumulate unboundedly and fire in a single tick on coupling or lock takeover.
        /// </summary>
        public static void ClearAccumulatedForcesAndTorque(this Part part)
        {
            if (part == null) return;

            part.forces?.Clear();
            part.force.Zero();
            part.torque.Zero();

            var rbPart = part.RigidBodyPart;
            if (rbPart != null && rbPart != part)
            {
                rbPart.forces?.Clear();
                rbPart.force.Zero();
                rbPart.torque.Zero();
            }
        }

        /// <summary>
        /// Makes a part immortal based on the parameter
        /// </summary>
        public static void SetImmortal(this Part part, bool immortal)
        {
            if (part == null) return;

            if (immortal)
            {
                if (!float.IsPositiveInfinity(part.crashTolerance) && !SavedTolerances.TryGetValue(part, out _))
                {
                    SavedTolerances.Add(part, new OriginalPartTolerances
                    {
                        GTolerance = part.gTolerance,
                        MaxPressure = part.maxPressure,
                        CrashTolerance = part.crashTolerance
                    });
                }

                part.gTolerance = double.PositiveInfinity;
                part.maxPressure = double.PositiveInfinity;
                part.crashTolerance = float.PositiveInfinity;
            }
            else
            {
                if (SavedTolerances.TryGetValue(part, out var saved))
                {
                    part.gTolerance = saved.GTolerance;
                    part.maxPressure = saved.MaxPressure;
                    part.crashTolerance = saved.CrashTolerance;
                    SavedTolerances.Remove(part);
                }
                else if (part.partInfo != null && part.partInfo.partPrefab != null)
                {
                    part.gTolerance = part.partInfo.partPrefab.gTolerance;
                    part.maxPressure = part.partInfo.partPrefab.maxPressure;
                    part.crashTolerance = part.partInfo.partPrefab.crashTolerance;
                }
            }

            if (part.rb)
            {
                //part.rb.isKinematic = immortal;

                //Do not change this value as otherwise you can't grab ladders or right-click on vessels that are controlled by other players
                //part.rb.detectCollisions = !immortal;

                var buoyancy = part.GetComponent<PartBuoyancy>();
                if (buoyancy)
                {
                    buoyancy.enabled = !immortal;
                }

                var pqsPartCollider = part.GetComponent<PQS_PartCollider>();
                if (pqsPartCollider)
                {
                    pqsPartCollider.enabled = !immortal;
                }

                var collisionEnhancer = part.GetComponent<CollisionEnhancer>();
                if (collisionEnhancer)
                {
                    collisionEnhancer.enabled = !immortal;
                }
            }
            if (part.attachJoint)
            {
                if (immortal)
                {
                    part.attachJoint.SetUnbreakable(true, part.rigidAttachment);
                }
                else
                {
                    part.ResetJoints();
                }
            }

            //Do not set this as then you can't click on parts
            //part.SetDetectCollisions(!immortal);

            //Do not remove the colliders as then you can't dock
            //if (part.collider != null)
            //    part.collider.enabled = !immortal;
        }
    }
}
