using LunaConfigNode;
using LunaConfigNode.CfgNode;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Server.System.Vessel.Classes
{
    public class Vessel
    {
        private static readonly HashSet<string> KnownVesselNodes = new HashSet<string>(StringComparer.Ordinal)
        {
            "PART",
            "ORBIT",
            "ACTIONGROUPS",
            "DISCOVERY",
            "FLIGHTPLAN",
            "TARGET",
            "WAYPOINT",
            "CTRLSTATE",
            "VESSELMODULES"
        };

        public MixedCollection<string, string> Fields;
        public MixedCollection<uint, Part> Parts;
        public MixedCollection<string, string> Orbit;
        public MixedCollection<string, string> ActionGroups;

        public readonly ConfigNode Discovery;
        public readonly ConfigNode FlightPlan;
        public readonly ConfigNode Target;
        public readonly ConfigNode Waypoint;
        public readonly ConfigNode CtrlState;
        public readonly ConfigNode VesselModules;
        public readonly List<ConfigNode> ExtraNodes;

        private static ConfigNode ParseVesselConfigNode(string vesselText)
        {
            var trimmed = (vesselText ?? string.Empty).Trim();
            if (trimmed.StartsWith("{") && trimmed.EndsWith("}"))
                trimmed = trimmed.Substring(1, trimmed.Length - 2);

            return new ConfigNode(trimmed);
        }

        public Vessel(ConfigNode cfgNode)
        {
            Fields = new MixedCollection<string, string>(cfgNode.GetAllValues());
            Parts = new MixedCollection<uint, Part>(cfgNode.GetNodes("PART").Select(n =>
            {
                uint.TryParse(n.Value.GetValues("uid").FirstOrDefault()?.Value, out var uid);
                return new CfgNodeValue<uint, Part>(uid, new Part(n.Value));
            }));
            var orbitNode = cfgNode.GetNodes("ORBIT").FirstOrDefault()?.Value;
            if (orbitNode == null)
                throw new FormatException("Vessel config node is missing required ORBIT sub-node.");
            Orbit = new MixedCollection<string, string>(orbitNode.GetAllValues().Select(n => new CfgNodeValue<string, string>(n.Key, n.Value)));
            var actionGroupsNode = cfgNode.GetNodes("ACTIONGROUPS").FirstOrDefault()?.Value;
            ActionGroups = actionGroupsNode != null
                ? new MixedCollection<string, string>(actionGroupsNode.GetAllValues().Select(n => new CfgNodeValue<string, string>(n.Key, n.Value)))
                : new MixedCollection<string, string>(Enumerable.Empty<CfgNodeValue<string, string>>());

            Discovery = cfgNode.GetNodes("DISCOVERY").FirstOrDefault()?.Value;
            FlightPlan = cfgNode.GetNodes("FLIGHTPLAN").FirstOrDefault()?.Value;
            Target = cfgNode.GetNodes("TARGET").FirstOrDefault()?.Value;
            Waypoint = cfgNode.GetNodes("WAYPOINT").FirstOrDefault()?.Value;
            CtrlState = cfgNode.GetNodes("CTRLSTATE").FirstOrDefault()?.Value;
            VesselModules = cfgNode.GetNodes("VESSELMODULES").FirstOrDefault()?.Value;
            ExtraNodes = cfgNode.GetAllNodes()
                .Where(n => n != null && !KnownVesselNodes.Contains(n.Name))
                .ToList();
        }

        public Vessel(string vesselText) : this(ParseVesselConfigNode(vesselText)) { }

        public Part GetPart(uint partFlightId)
        {
            return Parts.GetSingle(partFlightId)?.Value;
        }

        public string GetOrbitingBodyName()
        {
            var body = Orbit.GetSingle("body")?.Value;
            if (!string.IsNullOrEmpty(body)) return body;

            var ident = Orbit.GetSingle("IDENT")?.Value;
            if (!string.IsNullOrEmpty(ident))
            {
                // IDENT format is usually "Squad/Sun" or "OPM/Sarnus"
                var parts = ident.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length > 0) return parts.Last();
            }

            return "Unknown";
        }

        public override string ToString()
        {
            var builder = new StringBuilder();

            CfgNodeWriter.WriteValues(Fields.GetAll(), 0, builder);

            CfgNodeWriter.InitializeNode("ORBIT", 0, builder);
            CfgNodeWriter.WriteValues(Orbit.GetAll(), 1, builder);
            CfgNodeWriter.FinishNode(0, builder);
            builder.AppendLine();

            foreach (var part in Parts.GetAllValues())
            {
                builder.AppendLine(part.ToString());
            }

            CfgNodeWriter.InitializeNode("ACTIONGROUPS", 0, builder);
            CfgNodeWriter.WriteValues(ActionGroups.GetAll(), 1, builder);
            CfgNodeWriter.FinishNode(0, builder);
            builder.AppendLine();

            if (Discovery != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(Discovery));
            if (FlightPlan != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(FlightPlan));
            if (Target != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(Target));
            if (Waypoint != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(Waypoint));
            if (CtrlState != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(CtrlState));
            if (VesselModules != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(VesselModules));

            if (ExtraNodes != null)
            {
                foreach (var extraNode in ExtraNodes)
                {
                    if (extraNode != null)
                        builder.AppendLine(CfgNodeWriter.WriteConfigNode(extraNode));
                }
            }

            return builder.ToString().TrimEnd();
        }
    }
}
