using Server.Context;
using Server.Events;
using Server.Log;
using Server.Settings.Structures;
using Server.System.Scenario;
using Server.System.Vessel;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System
{
    public class BackupSystem
    {
        //Subscribe to the exit event so a backup is performed when closing the server
        static BackupSystem() => ExitEvent.ServerClosing += RunBackup;

        private static readonly object LockObj = new object();

        private static readonly ConcurrentDictionary<Task, byte> PendingBackupTasks = new ConcurrentDictionary<Task, byte>();

        private static volatile bool _hasPendingChanges;

        public static void MarkDirty() => _hasPendingChanges = true;

        internal static Task SchedulePostDisconnectBackupAsync()
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            PendingBackupTasks.TryAdd(tcs.Task, 0);
            _ = Task.Run(async () =>
            {
                try
                {
                    await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));
                    await ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));
                    RunBackup();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error in post-disconnect backup: {e}");
                }
                finally
                {
                    PendingBackupTasks.TryRemove(tcs.Task, out _);
                    tcs.TrySetResult(true);
                }
            });

            return tcs.Task;
        }

        public static async Task WaitForPendingBackupsAsync(TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (!PendingBackupTasks.IsEmpty)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    break;

                var pending = PendingBackupTasks.Keys.ToArray();
                if (pending.Length == 0)
                    break;

                await Task.WhenAny(Task.WhenAll(pending), Task.Delay(remaining)).ConfigureAwait(false);
            }
        }

        public static async Task PerformBackupsAsync(CancellationToken token)
        {
            while (ServerContext.ServerRunning)
            {
                if (ServerContext.PlayerCount > 0 || _hasPendingChanges)
                {
                    RunBackup();
                }

                try
                {
                    await Task.Delay(IntervalSettings.SettingsStore.BackupIntervalMs, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        public static void RunBackup()
        {
            lock (LockObj)
            {
                _hasPendingChanges = false;
                LunaLog.Debug("Performing backups...");
                try
                {
                    VesselStoreSystem.BackupVessels();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error backing up vessels: {e}");
                }

                try
                {
                    WarpSystem.BackupSubspaces();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error backing up subspaces: {e}");
                }

                try
                {
                    TimeSystem.BackupStartTime();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error backing up start time: {e}");
                }

                try
                {
                    ScenarioStoreSystem.BackupScenarios();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error backing up scenarios: {e}");
                }

                LunaLog.Debug("Backups done");
            }
        }
    }
}
