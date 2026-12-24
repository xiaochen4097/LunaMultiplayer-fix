using LmpClient.Extensions;
using LmpClient.Utilities;
using System;

namespace LmpClient.VesselUtilities
{
    public class VesselSerializer
    {
        /// <summary>
        /// Deserialize a byte array into a protovessel
        /// </summary>
        public static ProtoVessel DeserializeVessel(byte[] data, int numBytes)
        {
            try
            {
                var vesselNode = data.DeserializeToConfigNode(numBytes);
                var configGuid = vesselNode?.GetValue("pid");

                return CreateSafeProtoVesselFromConfigNode(vesselNode, new Guid(configGuid));
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error while deserializing vessel: {e}");
                return null;
            }
        }

        /// <summary>
        /// Serialize a protovessel into a byte array
        /// </summary>
        public static byte[] SerializeVessel(ProtoVessel protoVessel)
        {
            return PreSerializationChecks(protoVessel, out var configNode) ? configNode.Serialize() : new byte[0];
        }

        /// <summary>
        /// Serializes a vessel to a preallocated array (avoids garbage generation)
        /// </summary>
        public static void SerializeVesselToArray(ProtoVessel protoVessel, byte[] data, out int numBytes)
        {
            if (PreSerializationChecks(protoVessel, out var configNode))
            {
                configNode.SerializeToArray(data, out numBytes);
            }
            else
            {
                numBytes = 0;
            }
        }

        /// <summary>
        /// Serializes a vessel to a reusable buffer, expanding the buffer if needed for large modded vessels.
        /// </summary>
        public static void SerializeVesselToBuffer(ProtoVessel protoVessel, ref byte[] data, out int numBytes)
        {
            if (PreSerializationChecks(protoVessel, out var configNode))
            {
                configNode.SerializeToBuffer(ref data, out numBytes);
            }
            else
            {
                numBytes = 0;
            }
        }

        /// <summary>
        /// Creates a protovessel from a ConfigNode
        /// </summary>
        public static ProtoVessel CreateSafeProtoVesselFromConfigNode(ConfigNode inputNode, Guid protoVesselId)
        {
            try
            {
                //Cannot create a protovessel if HighLogic.CurrentGame is null as we don't have a CrewRoster
                //and the protopartsnapshot constructor needs it
                if (HighLogic.CurrentGame == null)
                    return null;

                //Pre-construction sanitisation pass: catches vessels whose wire-side ConfigNode
                //already contains "Infinity"/"NaN" inside DISCOVERY (asteroids/comets that
                //round-tripped through the bug on a peer). The sister post-construction pass in
                //VesselLoader catches the case this one cannot see -- vessels with no DISCOVERY
                //sub-node at all, where stock KSP's ProtoVessel constructor synthesises the
                //offending values itself.
                DiscoveryInfoSanitizer.SanitizeVesselNode(inputNode, protoVesselId, "wire-input");

                //Remap ORBIT.REF by body name when planet packs (Kopernicus/RSS) assign different local body indices.
                RemapOrbitReferenceBody(inputNode, protoVesselId);

                //Cannot reuse the Protovessel to save memory garbage as it does not have any clear method :(
                return new ProtoVessel(inputNode, HighLogic.CurrentGame);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Damaged vessel {protoVesselId}, exception: {e}");
                return null;
            }
        }

        #region Private methods

        private static void RemapOrbitReferenceBody(ConfigNode vesselNode, Guid protoVesselId)
        {
            if (vesselNode == null || FlightGlobals.Bodies == null || FlightGlobals.Bodies.Count == 0)
                return;

            var orbitNode = vesselNode.GetNode("ORBIT");
            if (orbitNode == null) return;

            var candidateName = orbitNode.GetValue("body");
            if (string.IsNullOrEmpty(candidateName))
                candidateName = orbitNode.GetValue("IDENT");

            if (string.IsNullOrEmpty(candidateName))
                return;

            var resolvedBody = ResolveCelestialBodyByName(candidateName);
            if (resolvedBody == null)
                return;

            var refStr = orbitNode.GetValue("REF");
            if (!int.TryParse(refStr, out var currentRef) || currentRef != resolvedBody.flightGlobalsIndex)
            {
                LunaLog.Log($"[LMP]: Remapped ORBIT.REF for vessel {protoVesselId} from '{refStr}' to {resolvedBody.flightGlobalsIndex} ('{resolvedBody.bodyName}').");
                orbitNode.SetValue("REF", resolvedBody.flightGlobalsIndex, true);
            }
        }

        internal static CelestialBody ResolveCelestialBodyByName(string bodyIdentifier)
        {
            if (string.IsNullOrEmpty(bodyIdentifier) || FlightGlobals.Bodies == null)
                return null;

            var trimmed = bodyIdentifier.Trim();
            var body = FlightGlobals.GetBodyByName(trimmed);
            if (body != null)
                return body;

            // Kopernicus / stock IDENT values can be formatted as "Squad/Kerbin" or "OPM/Sarnus".
            var slashIdx = trimmed.LastIndexOf('/');
            if (slashIdx >= 0 && slashIdx < trimmed.Length - 1)
            {
                var shortName = trimmed.Substring(slashIdx + 1);
                body = FlightGlobals.GetBodyByName(shortName);
                if (body != null)
                    return body;
            }

            return null;
        }

        private static bool PreSerializationChecks(ProtoVessel protoVessel, out ConfigNode configNode)
        {
            configNode = new ConfigNode();

            if (protoVessel == null)
            {
                LunaLog.LogError("[LMP]: Cannot serialize a null protovessel");
                return false;
            }

            try
            {
                protoVessel.Save(configNode);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error while saving vessel: {e}");
                return false;
            }

            // Ensure ORBIT carries a body identifier so Kopernicus/RSS peers with differing body indices can remap REF.
            var orbitNode = configNode.GetNode("ORBIT");
            if (orbitNode != null && !orbitNode.HasValue("IDENT") && FlightGlobals.Bodies != null)
            {
                if (int.TryParse(orbitNode.GetValue("REF"), out var refIdx) && refIdx >= 0 && refIdx < FlightGlobals.Bodies.Count)
                {
                    var body = FlightGlobals.Bodies[refIdx];
                    if (body != null && !string.IsNullOrEmpty(body.bodyName))
                        orbitNode.AddValue("IDENT", body.bodyName);
                }
            }

            var vesselId = new Guid(configNode.GetValue("pid"));

            //Defend against NaN orbits
            if (configNode.VesselHasNaNPosition())
            {
                LunaLog.LogError($"[LMP]: Vessel {vesselId} has NaN position");
                return false;
            }

            return true;
        }

        #endregion
    }
}
