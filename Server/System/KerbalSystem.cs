using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Properties;
using Server.Server;
using System;
using System.IO;
using System.Linq;

namespace Server.System
{
    public class KerbalSystem
    {
        public static readonly string KerbalsPath = Path.Combine(ServerContext.UniverseDirectory, "Kerbals");

        internal static bool IsSafeKerbalName(string kerbalName)
        {
            if (string.IsNullOrWhiteSpace(kerbalName)) return false;
            if (kerbalName == "." || kerbalName.Contains("..")) return false;
            if (kerbalName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            if (kerbalName.Contains("/") || kerbalName.Contains("\\")) return false;

            try
            {
                var basePath = Path.GetFullPath(KerbalsPath);
                var combinedPath = Path.GetFullPath(Path.Combine(basePath, $"{kerbalName}.txt"));
                var baseWithSeparator = basePath.EndsWith(Path.DirectorySeparatorChar.ToString())
                    ? basePath
                    : basePath + Path.DirectorySeparatorChar;
                var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                return combinedPath.StartsWith(baseWithSeparator, comparison) && combinedPath.Length > baseWithSeparator.Length;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static void GenerateDefaultKerbals()
        {
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Jebediah Kerman.txt"), Resources.Jebediah_Kerman);
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Bill Kerman.txt"), Resources.Bill_Kerman);
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Bob Kerman.txt"), Resources.Bob_Kerman);
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Valentina Kerman.txt"), Resources.Valentina_Kerman);
        }

        public static void HandleKerbalProto(ClientStructure client, KerbalProtoMsgData data)
        {
            var kerbalName = data?.Kerbal?.KerbalName;
            if (!IsSafeKerbalName(kerbalName))
            {
                LunaLog.Warning($"Rejecting kerbal proto with unsafe name '{kerbalName}' from: {client?.PlayerName}");
                return;
            }

            LunaLog.Debug($"Saving kerbal {kerbalName} from {client.PlayerName}");

            var path = Path.Combine(KerbalsPath, $"{kerbalName}.txt");
            FileHandler.WriteToFile(path, data.Kerbal.KerbalData, data.Kerbal.NumBytes);

            MessageQueuer.RelayMessage<KerbalSrvMsg>(client, data);
        }

        public static void HandleKerbalsRequest(ClientStructure client)
        {
            var kerbalFiles = FileHandler.GetFilesInPath(KerbalsPath);
            var kerbalsData = kerbalFiles.Select(k =>
            {
                var kerbalData = FileHandler.ReadFile(k);
                return new KerbalInfo
                {
                    KerbalData = kerbalData,
                    NumBytes = kerbalData.Length,
                    KerbalName = Path.GetFileNameWithoutExtension(k)
                };
            });
            LunaLog.Debug($"Sending {client.PlayerName} {kerbalFiles.Length} kerbals...");

            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<KerbalReplyMsgData>();
            msgData.Kerbals = kerbalsData.ToArray();
            msgData.KerbalsCount = msgData.Kerbals.Length;

            MessageQueuer.SendToClient<KerbalSrvMsg>(client, msgData);
        }

        public static void HandleKerbalRemove(ClientStructure client, KerbalRemoveMsgData message)
        {
            var kerbalToRemove = message?.KerbalName;
            if (!IsSafeKerbalName(kerbalToRemove))
            {
                LunaLog.Warning($"Rejecting kerbal removal with unsafe name '{kerbalToRemove}' from: {client?.PlayerName}");
                return;
            }

            LunaLog.Debug($"Removing kerbal {kerbalToRemove} from {client.PlayerName}");
            FileHandler.FileDelete(Path.Combine(KerbalsPath, $"{kerbalToRemove}.txt"));

            MessageQueuer.RelayMessage<KerbalSrvMsg>(client, message);
        }
    }
}
