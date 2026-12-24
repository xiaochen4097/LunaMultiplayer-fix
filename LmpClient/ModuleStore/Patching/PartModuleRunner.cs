using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LmpClient.ModuleStore.Patching
{
    /// <summary>
    /// This class intention is to patch part modules methods so if they modify a field that is persistent it triggers an event
    /// </summary>
    public class PartModuleRunner
    {
        public static bool Ready => _awakeTask != null && _awakeTask.IsCompleted;
        private static Task _awakeTask;
        private static double _percentage;


        /// <summary>
        /// Call this method to scan all the PartModules and patch the methods
        /// </summary>
        public static void Awake()
        {
            if (_awakeTask != null) return;

            _awakeTask = Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                var patchedTypes = 0;
                var failedTypes = 0;

                try
                {
                    var partModules = FieldModuleStore.GetAllPartModuleTypes()
                        .Where(myType => FieldModuleStore.CustomizedModuleBehaviours.ContainsKey(myType.Name))
                        .ToArray();

                    if (partModules.Length == 0)
                    {
                        Interlocked.Exchange(ref _percentage, 1d);
                        LunaLog.Log("[LMP]: PartModuleRunner found 0 customized PartModule types to patch.");
                        return;
                    }

                    // Patch sequentially: Harmony 2's internal patching pipeline is not thread-safe for concurrent Patch() calls.
                    for (var i = 0; i < partModules.Length; i++)
                    {
                        var partModule = partModules[i];
                        try
                        {
                            PartModulePatcher.PatchFieldsAndMethods(partModule);
                            patchedTypes++;
                        }
                        catch (Exception ex)
                        {
                            failedTypes++;
                            LunaLog.LogError($"Exception patching module {partModule.Name} from assembly {partModule.Assembly.GetName().Name}: {ex.Message}");
                        }
                        finally
                        {
                            Interlocked.Exchange(ref _percentage, (double)(i + 1) / partModules.Length);
                        }
                    }

                    sw.Stop();
                    LunaLog.Log($"[LMP]: PartModuleRunner finished patching {patchedTypes}/{partModules.Length} customized PartModule type(s) ({failedTypes} failed) in {sw.ElapsedMilliseconds} ms.");
                }
                catch (Exception ex)
                {
                    Interlocked.Exchange(ref _percentage, 1d);
                    LunaLog.LogError($"[LMP]: Unexpected error in PartModuleRunner: {ex}");
                }
            });

            _awakeTask.ConfigureAwait(false);
        }

        /// <summary>
        /// Reads the percentage in a thread safe manner
        /// </summary>
        /// <returns></returns>
        public static string GetPercentage()
        {
            return (Interlocked.CompareExchange(ref _percentage, 0, 0) * 100).ToString("0.##");
        }
    }
}
