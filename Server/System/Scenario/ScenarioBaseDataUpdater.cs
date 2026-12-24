using LunaConfigNode.CfgNode;
using Server.Log;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        #region Semaphore

        /// <summary>
        /// To not overwrite our own data we use a lock
        /// </summary>
        private static readonly ConcurrentDictionary<string, object> Semaphore = new ConcurrentDictionary<string, object>();

        private static readonly ConcurrentDictionary<Task, byte> PendingTasks = new ConcurrentDictionary<Task, byte>();

        #endregion

        internal static object GetScenarioLock(string scenarioModule) => Semaphore.GetOrAdd(scenarioModule, _ => new object());

        internal static Task RunTrackedAsync(Action action, string operationName)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            PendingTasks.TryAdd(tcs.Task, 0);
            _ = Task.Run(() =>
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error in {operationName}: {e}");
                }
                finally
                {
                    PendingTasks.TryRemove(tcs.Task, out _);
                    tcs.TrySetResult(true);
                }
            });

            return tcs.Task;
        }

        public static async Task WaitForPendingUpdatesAsync(TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (!PendingTasks.IsEmpty)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    break;

                var pending = PendingTasks.Keys.ToArray();
                if (pending.Length == 0)
                    break;

                await Task.WhenAny(Task.WhenAll(pending), Task.Delay(remaining)).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Creates a ConfigNode from raw bytes, stripping the outer { } braces that KSP's
        /// ConfigNode.WriteNode() adds. LunaConfigNode's parser wraps braced content in an
        /// unnamed child node, which causes GetValue() on the root to return null.
        /// </summary>
        private static ConfigNode ParseClientConfigNode(byte[] data, int numBytes, string nodeName)
        {
            var raw = Encoding.UTF8.GetString(data, 0, numBytes);
            var trimmed = raw.Trim();

            // KSP serializes unnamed ConfigNodes as "{\n\tkey = val\n}" — strip the wrapper
            if (trimmed.StartsWith("{") && trimmed.EndsWith("}"))
                trimmed = trimmed.Substring(1, trimmed.Length - 2);

            return new ConfigNode(trimmed) { Name = nodeName };
        }

        /// <summary>
        /// Raw updates a scenario in the dictionary, stripping outer { } braces
        /// that KSP's ConfigNode serializer adds (same fix as ParseClientConfigNode).
        /// </summary>
        public static void RawConfigNodeInsertOrUpdate(string scenarioModule, string scenarioAsConfigNode)
        {
            _ = RunTrackedAsync(() =>
            {
                var trimmed = ScenarioStoreSystem.StripOuterBraces(scenarioAsConfigNode);
                var isManaged = ScenarioStoreSystem.IsServerManagedScenario(scenarioModule);
                var scenario = isManaged
                    ? new ConfigNode(trimmed) { Name = scenarioModule }
                    : ScenarioStoreSystem.TryParseScenarioConfigNode(scenarioModule, trimmed);

                lock (GetScenarioLock(scenarioModule))
                {
                    if (!isManaged)
                        ScenarioStoreSystem.RawScenarios[scenarioModule] = trimmed;

                    ScenarioStoreSystem.CurrentScenarios.AddOrUpdate(scenarioModule, scenario, (key, existingVal) => scenario);
                }

                BackupSystem.MarkDirty();
            }, $"RawConfigNodeInsertOrUpdate({scenarioModule})");
        }
    }
}
