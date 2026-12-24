using System;
using System.Collections.Concurrent;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Events;
using LmpCommon;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;

namespace LmpClient.Systems.ModApi
{
    public class ModApiMessageHandler : SubSystem<ModApiSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg?.Data is ModMsgData msgData)) return;
            if (string.IsNullOrEmpty(msgData.ModName) || msgData.Data == null || msgData.NumBytes < 0 || msgData.NumBytes > msgData.Data.Length)
            {
                LunaLog.LogWarning($"[LMP]: Ignoring malformed mod message (ModName='{msgData.ModName}', NumBytes={msgData.NumBytes}, BufferLength={msgData.Data?.Length ?? 0}).");
                return;
            }

            try
            {
                var modData = Common.TrimArray(msgData.Data, msgData.NumBytes);
                ModApiEvent.onModMessageReceived.Fire(msgData.ModName, modData);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error dispatching mod message for '{msgData.ModName}': {e}");
            }
        }
    }
}
