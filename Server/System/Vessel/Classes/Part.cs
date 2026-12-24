using LunaConfigNode;
using LunaConfigNode.CfgNode;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Server.System.Vessel.Classes
{
    public class Part
    {
        private static readonly HashSet<string> KnownPartNodes = new HashSet<string>(StringComparer.Ordinal)
        {
            "MODULE",
            "RESOURCE",
            "EVENTS",
            "ACTIONS",
            "EFFECTS",
            "PARTDATA",
            "VESSELNAMING"
        };

        public MixedCollection<string, string> Fields;
        public MixedCollection<string, ConfigNode> Modules;
        public MixedCollection<string, ConfigNode> Resources;
        public ConfigNode Events;
        public ConfigNode Actions;
        public ConfigNode Effects;
        public ConfigNode Partdata;
        public ConfigNode VesselNaming;
        public List<ConfigNode> ExtraNodes;

        public Part(ConfigNode cfgNode)
        {
            Fields = new MixedCollection<string, string>(cfgNode.GetAllValues());
            Modules = new MixedCollection<string, ConfigNode>(cfgNode.GetNodes("MODULE").Select(m => new CfgNodeValue<string, ConfigNode>(m.Value.GetValue("name")?.Value ?? string.Empty, m.Value)));
            Resources = new MixedCollection<string, ConfigNode>(cfgNode.GetNodes("RESOURCE").Select(m => new CfgNodeValue<string, ConfigNode>(m.Value.GetValue("name")?.Value ?? string.Empty, m.Value)));

            Events = cfgNode.GetNode("EVENTS")?.Value;
            Actions = cfgNode.GetNode("ACTIONS")?.Value;
            Effects = cfgNode.GetNode("EFFECTS")?.Value;
            Partdata = cfgNode.GetNode("PARTDATA")?.Value;
            VesselNaming = cfgNode.GetNode("VESSELNAMING")?.Value;
            ExtraNodes = cfgNode.GetAllNodes()
                .Where(n => n != null && !KnownPartNodes.Contains(n.Name))
                .ToList();
        }

        public ConfigNode GetSingleModule(string moduleName)
        {
            return GetModule(moduleName, 0);
        }

        public ConfigNode GetModule(string moduleName, int moduleIndex = 0)
        {
            if (string.IsNullOrEmpty(moduleName) || moduleIndex < 0)
                return null;

            var matchIndex = 0;
            foreach (var module in Modules.GetAll())
            {
                if (string.Equals(module.Key, moduleName, StringComparison.Ordinal))
                {
                    if (matchIndex == moduleIndex)
                        return module.Value;
                    matchIndex++;
                }
            }

            return null;
        }

        public override string ToString()
        {
            var builder = new StringBuilder();

            CfgNodeWriter.InitializeNode("PART", 1, builder);

            CfgNodeWriter.WriteValues(Fields.GetAll(), 1, builder);

            if (Events != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(Events));
            if (Actions != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(Actions));
            if (Effects != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(Effects));
            if (Partdata != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(Partdata));

            foreach (var module in Modules.GetAll())
            {
                builder.AppendLine(CfgNodeWriter.WriteConfigNode(module.Value));
            }

            foreach (var resource in Resources.GetAll())
            {
                builder.AppendLine(CfgNodeWriter.WriteConfigNode(resource.Value));
            }

            if (VesselNaming != null) builder.AppendLine(CfgNodeWriter.WriteConfigNode(VesselNaming));

            if (ExtraNodes != null)
            {
                foreach (var extraNode in ExtraNodes)
                {
                    if (extraNode != null)
                        builder.AppendLine(CfgNodeWriter.WriteConfigNode(extraNode));
                }
            }

            CfgNodeWriter.FinishNode(1, builder);

            return builder.ToString();
        }
    }
}
