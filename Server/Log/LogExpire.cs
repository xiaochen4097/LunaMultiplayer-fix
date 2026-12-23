using LmpCommon.Time;
using Server.Settings.Structures;
using Server.System;
using System;
using System.IO;

namespace Server.Log
{
    public class LogExpire
    {
        //Do not use filehandler on log as it's on it's own way
        private static string LogDirectory => LunaLog.LogFolder;

        public static void ExpireLogs()
        {
            //Check if the ExpireLogs setting is enabled and directory exists
            if (LogSettings.SettingsStore.ExpireLogs > 0 && FileHandler.FolderExists(LogDirectory))
                foreach (var logFile in FileHandler.GetFilesInPath(LogDirectory))
                    RemoveExpiredLog(logFile);
        }

        private static void RemoveExpiredLog(string logFile)
        {
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (string.Equals(Path.GetFullPath(logFile), Path.GetFullPath(LunaLog.LogFilename), comparison))
                return;

            //If the file is older than a day, delete it
            if (File.GetCreationTime(logFile).AddDays(LogSettings.SettingsStore.ExpireLogs) < LunaNetworkTime.Now)
            {
                LunaLog.Debug($"Deleting saved log '{Path.GetFileNameWithoutExtension(logFile)}', reason: Expired!");
                try
                {
                    FileHandler.FileDelete(logFile);
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Exception while trying to delete '{logFile}'!, Exception: {e.Message}");
                }
            }
        }
    }
}
