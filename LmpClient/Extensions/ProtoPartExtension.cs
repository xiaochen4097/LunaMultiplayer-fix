namespace LmpClient.Extensions
{
    public static class ProtoPartExtension
    {
        /// <summary>
        /// Finds a proto part resource snapshot in a proto part snapshot without generating garbage. Returns null if not found
        /// </summary>
        public static ProtoPartResourceSnapshot FindResourceInProtoPart(this ProtoPartSnapshot protoPart, string resourceName)
        {
            if (protoPart == null || protoPart.resources == null) return null;

            for (var i = 0; i < protoPart.resources.Count; i++)
            {
                if (protoPart.resources[i].resourceName == resourceName)
                    return protoPart.resources[i];
            }
            return null;
        }


        /// <summary>
        /// Finds a module in a proto part module without generating garbage. Returns null if not found
        /// </summary>
        public static ProtoPartModuleSnapshot FindProtoPartModuleInProtoPart(this ProtoPartSnapshot part, string moduleName)
        {
            return FindProtoPartModuleInProtoPart(part, moduleName, 0);
        }

        /// <summary>
        /// Finds the <paramref name="moduleIndex"/>-th (0-based) module matching <paramref name="moduleName"/>
        /// in a proto part snapshot without generating garbage. Returns null if not found.
        /// </summary>
        public static ProtoPartModuleSnapshot FindProtoPartModuleInProtoPart(this ProtoPartSnapshot part, string moduleName, int moduleIndex)
        {
            if (part == null || part.modules == null || string.IsNullOrEmpty(moduleName) || moduleIndex < 0)
                return null;

            var matchIndex = 0;
            for (var i = 0; i < part.modules.Count; i++)
            {
                if (part.modules[i] != null && part.modules[i].moduleName == moduleName)
                {
                    if (matchIndex == moduleIndex)
                        return part.modules[i];
                    matchIndex++;
                }
            }

            return null;
        }
    }
}
