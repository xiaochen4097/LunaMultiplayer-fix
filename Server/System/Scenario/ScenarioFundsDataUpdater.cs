using System.Globalization;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// We received a funds message so update the scenario file accordingly
        /// </summary>
        public static void WriteFundsDataToFile(double funds)
        {
            _ = RunTrackedAsync(() =>
            {
                lock (GetScenarioLock("Funding"))
                {
                    if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("Funding", out var scenario)) return;

                    scenario.UpdateValue("funds", funds.ToString(CultureInfo.InvariantCulture));
                }

                BackupSystem.MarkDirty();
            }, "WriteFundsDataToFile");
        }
    }
}
