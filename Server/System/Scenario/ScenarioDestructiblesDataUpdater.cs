using System.Globalization;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// We received a facility destroy/repair message so update the scenario file accordingly
        /// </summary>
        public static void WriteRepairedDestroyedDataToFile(string facilityId, bool intact)
        {
            _ = RunTrackedAsync(() =>
            {
                lock (GetScenarioLock("ScenarioDestructibles"))
                {
                    if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("ScenarioDestructibles", out var scenario)) return;

                    var facilityNode = scenario.GetNode(facilityId)?.Value;
                    if (facilityNode == null) return;

                    facilityNode.UpdateValue("intact", intact.ToString(CultureInfo.InvariantCulture));
                }

                BackupSystem.MarkDirty();
            }, "WriteRepairedDestroyedDataToFile");
        }
    }
}
