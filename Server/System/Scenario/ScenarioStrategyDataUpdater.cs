using LmpCommon.Message.Data.ShareProgress;
using Server.Log;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// We received a strategy message so update the scenario file accordingly
        /// </summary>
        public static void WriteStrategyDataToFile(StrategyInfo strategy)
        {
            _ = RunTrackedAsync(() =>
            {
                try
                {
                    var updated = false;
                    lock (GetScenarioLock("StrategySystem"))
                    {
                        if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("StrategySystem", out var scenario)) return;

                        var receivedNode = ParseClientConfigNode(strategy.Data, strategy.NumBytes, "STRATEGY");
                        if (receivedNode.IsEmpty()) return;

                        var strategiesNode = scenario.GetNode("STRATEGIES")?.Value;
                        if (strategiesNode != null)
                        {
                            var strategiesList = strategiesNode.GetNodes("STRATEGY").Select(v => v.Value);
                            var specificstrategyNode = strategiesList.FirstOrDefault(n =>
                            {
                                var name = n.GetValue("name");
                                return name != null && name.Value == strategy.Name;
                            });
                            if (specificstrategyNode != null)
                            {
                                strategiesNode.ReplaceNode(specificstrategyNode, receivedNode);
                            }
                            else
                            {
                                strategiesNode.AddNode(receivedNode);
                            }
                            updated = true;
                        }
                    }

                    if (updated)
                        BackupSystem.MarkDirty();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error updating strategy scenario data: {e}");
                }
            }, "WriteStrategyDataToFile");
        }
    }
}
