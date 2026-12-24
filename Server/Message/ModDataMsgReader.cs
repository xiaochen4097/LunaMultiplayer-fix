using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Log;
using Server.Message.Base;
using Server.Plugin;
using Server.Server;
using System;

namespace Server.Message
{
    public class ModDataMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            if (!(message?.Data is ModMsgData data)) return;

            if (string.IsNullOrEmpty(data.ModName) || data.Data == null || data.NumBytes < 0 || data.NumBytes > data.Data.Length)
            {
                LunaLog.Warning($"Ignoring malformed mod message from {client?.PlayerName ?? "unknown"} (ModName='{data.ModName}', NumBytes={data.NumBytes}, BufferLength={data.Data?.Length ?? 0}).");
                return;
            }

            byte[] isolatedCopy = null;
            var numBytes = data.NumBytes;
            if (LmpModInterface.HasModHandler(data.ModName))
            {
                isolatedCopy = new byte[numBytes];
                if (numBytes > 0)
                    Buffer.BlockCopy(data.Data, 0, isolatedCopy, 0, numBytes);
            }

            if (data.Relay)
                MessageQueuer.RelayMessage<ModSrvMsg>(client, data);

            if (isolatedCopy != null)
                LmpModInterface.OnModMessageReceived(client, data.ModName, isolatedCopy, numBytes);
        }
    }
}
