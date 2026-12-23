using LmpCommon;
using LmpCommon.Time;
using Server.Client;
using Server.Command;
using Server.Context;
using Server.Events;
using Server.Exit;
using Server.Log;
using Server.Plugin;
using Server.Server;
using Server.Settings;
using Server.Settings.Structures;
using Server.System;
using Server.System.Scenario;
using Server.System.Vessel;
using Server.Upnp;
using Server.Utilities;
using Server.Web;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.CommandLine;

namespace Server
{
    public class MainServer
    {
        public static readonly TaskFactory LongRunTaskFactory = new TaskFactory(TaskCreationOptions.LongRunning, TaskContinuationOptions.None);

        private static readonly TaskCompletionSource<bool> QuitSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        private static readonly WinExitSignal ExitSignal = OperatingSystem.IsWindows() ? new WinExitSignal() : null;

        private static readonly List<Task> TaskContainer = new List<Task>();

        public static readonly CancellationTokenSource CancellationTokenSrc = new CancellationTokenSource();

        private static bool IsRestart = false;
        private static bool MemoryDiagnosticsEnabled;
        private static string[] _startupArgs = Array.Empty<string>();
        private static int _shutdownInitiated;

        public static Task Main(string[] args)
        {
            _startupArgs = args ?? Array.Empty<string>();

            // Memory diagnostics are an opt-in operator tool. Gating them on a CLI flag
            // (rather than just the IntervalSettings entry) keeps the production log clean
            // by default and means turning diagnostics on for a hosted server is a single
            // launcher edit, not an XML edit followed by a restart.
            MemoryDiagnosticsEnabled = HasFlag(args, "--memorydiag");

            //Verify the .NET runtime before anything else so we can give users a clear,
            //actionable message instead of failing later with a confusing error.
            DotNetRuntimeChecker.EnsureCorrectRuntimeOrExit();

            Option<DirectoryInfo> dataDirectoryOption = new("--data-directory", ["-d"])
            {
                Description = "The location to store the server runtime data",
                DefaultValueFactory = parseResult => new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory)
            };

            dataDirectoryOption.AcceptExistingOnly();

            RootCommand rootCommand = new("Luna Multiplayer Server");
            rootCommand.Options.Add(dataDirectoryOption);

            rootCommand.SetAction((parseResult, cancellationToken) =>
            {
                ServerContext.SetDataDirectory(parseResult.GetValue(dataDirectoryOption).FullName);
                return RunServerAsync(cancellationToken);
            });

            return rootCommand.Parse(args ?? Array.Empty<string>()).InvokeAsync(new InvocationConfiguration {ProcessTerminationTimeout = null}, CancellationTokenSrc.Token);
        }

        private static async Task RunServerAsync(CancellationToken cancellationToken)
        {
            PosixSignalRegistration sigTermRegistration = null;
            PosixSignalRegistration sigIntRegistration = null;
            try
            {
                // Force culture to en-US to avoid 'System.Net.Sockets.resources' assembly load error.
                var ci = new CultureInfo("en-US");
                Thread.CurrentThread.CurrentCulture = ci;
                Thread.CurrentThread.CurrentUICulture = ci;

                if (OperatingSystem.IsWindows())
                    Console.Title = $"LMP {LmpVersioning.CurrentVersion}";

                Console.OutputEncoding = Encoding.UTF8;

                LunaLog.Info("Remember! Quit the server by using 'Control + C' so a backup is properly made before closing!");
                LunaLog.Info("Documentation available at https://github.com/LunaMultiplayer/LunaMultiplayer/wiki");

                if (OperatingSystem.IsWindows())
                    ExitSignal.Exit += (sender, args) =>
                    {
                        try
                        {
                            ExitAsync().Wait(TimeSpan.FromSeconds(4.5));
                        }
                        catch
                        {
                            // Best effort during OS shutdown; the process may be terminated at any moment.
                        }
                    };
                else
                {
                    //Register the ctrl+c event and exit signal if we are not on windows
                    Console.CancelKeyPress += (sender, args) =>
                    {
                        args.Cancel = true;
                        _ = ExitAsync();
                    };
                    sigTermRegistration = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx =>
                    {
                        ctx.Cancel = true;
                        _ = ExitAsync();
                    });
                    sigIntRegistration = PosixSignalRegistration.Create(PosixSignal.SIGINT, ctx =>
                    {
                        ctx.Cancel = true;
                        _ = ExitAsync();
                    });
                }

                AppDomain.CurrentDomain.ProcessExit += (sender, args) =>
                {
                    if (Volatile.Read(ref _shutdownInitiated) == 0)
                    {
                        try
                        {
                            BackupSystem.RunBackup();
                        }
                        catch
                        {
                            // Best effort fallback; the process is already exiting.
                        }
                    }
                };

                //We disable quick edit as otherwise when you select some text for copy/paste then you can't write to the console and server freezes
                //This just happens on windows....
                if (OperatingSystem.IsWindows())
                    ConsoleUtil.DisableConsoleQuickEdit();

                //We cannot run more than 6 instances ofd servers + clients as otherwise the sync time will fail (30 seconds / 5 seconds = 6) but we use 3 for safety
                if (GetRunningInstances() > 3)
                    throw new HandledException("Cannot run more than 3 servers at a time!");

                //Start the server clock
                ServerContext.ServerClock.Start();

                ServerContext.ServerStarting = true;

                //Set day for log change
                ServerContext.Day = LunaNetworkTime.Now.Day;

                LunaLog.Normal($"Luna Server version: {LmpVersioning.CurrentVersion} ({AppContext.BaseDirectory})");
                LunaLog.Normal($"Server Data Directory: {ServerContext.DataDirectory}");

                // Truncate the craft create/remove audit file so each server run starts with a clean log.
                CraftCreationAndRemovalLog.Initialize();

                Universe.CheckUniverse();
                LoadSettingsAndGroups();
                VesselStoreSystem.LoadExistingVessels();
                var scenariosCreated = ScenarioSystem.GenerateDefaultScenarios();
                ScenarioStoreSystem.LoadExistingScenarios(scenariosCreated);
                LmpPluginHandler.LoadPlugins();
                WarpSystem.Reset();
                TimeSystem.Reset();

                LunaLog.Normal($"Starting '{GeneralSettings.SettingsStore.ServerName}' on Address {ConnectionSettings.SettingsStore.ListenAddress} Port {ConnectionSettings.SettingsStore.Port}... ");

                LidgrenServer.SetupLidgrenServer();
                await LmpPortMapper.OpenLmpPortAsync();
                await LmpPortMapper.OpenWebPortAsync();
                ServerContext.ServerRunning = true;
                WebServer.StartWebServer();

                //Do not add the command handler thread to the TaskContainer as it's a blocking task
                _ = LongRunTaskFactory.StartNew(CommandHandler.ThreadMainAsync, CancellationTokenSrc.Token).Unwrap();

                TaskContainer.Add(LongRunTaskFactory.StartNew(WebServer.RefreshWebServerInformationAsync, CancellationTokenSrc.Token).Unwrap());

                TaskContainer.Add(LongRunTaskFactory.StartNew(LmpPortMapper.RefreshUpnpPortAsync, CancellationTokenSrc.Token).Unwrap());
                TaskContainer.Add(LongRunTaskFactory.StartNew(LogThread.RunLogThreadAsync, CancellationTokenSrc.Token).Unwrap());
                TaskContainer.Add(LongRunTaskFactory.StartNew(ClientMainThread.ThreadMainAsync, CancellationTokenSrc.Token).Unwrap());

                TaskContainer.Add(LongRunTaskFactory.StartNew(() => BackupSystem.PerformBackupsAsync(CancellationTokenSrc.Token), CancellationTokenSrc.Token).Unwrap());
                TaskContainer.Add(LongRunTaskFactory.StartNew(LidgrenServer.StartReceivingMessagesAsync, CancellationTokenSrc.Token).Unwrap());
                TaskContainer.Add(LongRunTaskFactory.StartNew(LidgrenMasterServer.RegisterWithMasterServerAsync, CancellationTokenSrc.Token).Unwrap());
                TaskContainer.Add(LongRunTaskFactory.StartNew(LidgrenMasterServer.CheckNATTypeAsync, CancellationTokenSrc.Token).Unwrap());

                TaskContainer.Add(LongRunTaskFactory.StartNew(VersionChecker.RefreshLatestVersionAsync, CancellationTokenSrc.Token).Unwrap());
                TaskContainer.Add(LongRunTaskFactory.StartNew(VersionChecker.DisplayNewVersionMsgAsync, CancellationTokenSrc.Token).Unwrap());

                if (MemoryDiagnosticsEnabled)
                {
                    LunaLog.Normal("Memory diagnostics enabled (--memorydiag). [MemDiag] lines will be written to the log.");
                    TaskContainer.Add(LongRunTaskFactory.StartNew(() => MemoryDiagnosticsLogger.LogMemoryDiagnosticsAsync(CancellationTokenSrc.Token), CancellationTokenSrc.Token).Unwrap());
                }
                TaskContainer.Add(LongRunTaskFactory.StartNew(() => GcSystem.PerformGarbageCollectionAsync(CancellationTokenSrc.Token), CancellationTokenSrc.Token).Unwrap());
                while (ServerContext.ServerStarting)
                    await Task.Delay(500, cancellationToken);

                LunaLog.Normal("All systems up and running. Поехали!");
                LmpPluginHandler.FireOnServerStart();

                await QuitSignal.Task;

                LmpPluginHandler.FireOnServerStop();

                LunaLog.Normal("So long and thanks for all the fish!");

                if (IsRestart)
                {
                    try
                    {
                        var startInfo = BuildRestartProcessStartInfo(Environment.ProcessPath, Environment.GetCommandLineArgs(), _startupArgs);
                        Process.Start(startInfo);
                    }
                    catch (Exception e)
                    {
                        LunaLog.Error($"Failed to start new server process after restart: {e}");
                    }
                }
            }
            catch (Exception e)
            {
                LunaLog.Fatal(e is HandledException ? e.Message : $"Error in main server thread, Exception: {e}");
                Console.ReadLine(); //Avoid closing automatically
            }
            finally
            {
                sigTermRegistration?.Dispose();
                sigIntRegistration?.Dispose();
            }
        }

        internal static ProcessStartInfo BuildRestartProcessStartInfo(string processPath, string[] commandLineArgs, string[] startupArgs)
        {
            if (string.IsNullOrEmpty(processPath))
            {
                var assemblyDirectory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
                var executableName = OperatingSystem.IsWindows() ? "Server.exe" : "Server";
                processPath = Path.Combine(assemblyDirectory, executableName);
            }

            var startInfo = new ProcessStartInfo { FileName = processPath };

            var args = commandLineArgs ?? Array.Empty<string>();
            if (string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase)
                && args.Length > 0
                && args[0].EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                startInfo.ArgumentList.Add(args[0]);
            }

            foreach (var arg in startupArgs ?? Array.Empty<string>())
                startInfo.ArgumentList.Add(arg);

            return startInfo;
        }

        private static void LoadSettingsAndGroups()
        {
            LunaLog.Debug("Loading groups...");
            GroupSystem.LoadGroups();
            LunaLog.Debug("Loading settings...");
            SettingsHandler.LoadSettings();
            SettingsHandler.ValidateDifficultySettings();
            DefaultSettingsChecker.WarnIfUsingDefaults();

            if (GeneralSettings.SettingsStore.ModControl)
            {
                LunaLog.Debug("Loading mod control...");
                ModFileSystem.LoadModFile();
            }

            if (OperatingSystem.IsWindows())
            {
                Console.Title += $" ({GeneralSettings.SettingsStore.ServerName})";
#if DEBUG
                Console.Title += " DEBUG";
#endif
            }
        }

        /// <summary>
        /// Return the number of running instances.
        /// </summary>
        private static int GetRunningInstances() => Process.GetProcessesByName("LunaServer.exe").Length;

        /// <summary>
        /// Case-insensitive check for a single command-line flag. Kept tiny on purpose: the
        /// server has historically had no CLI surface and we don't want to grow one accidentally.
        /// If we ever need more than two or three flags, swap this for a dedicated parser.
        /// </summary>
        private static bool HasFlag(string[] args, string flag)
        {
            if (args == null) return false;
            for (var i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Runs the exit logic
        /// </summary>
        private static Task ExitAsync() => ShutdownAsync("Server is shutting down", false);

        private static async Task ShutdownAsync(string reason, bool isRestart)
        {
            if (Interlocked.CompareExchange(ref _shutdownInitiated, 1, 0) != 0)
                return;

            LunaLog.Normal(isRestart
                ? "Restarting...  Please wait until all threads are finished"
                : "Exiting... Please wait until all threads are finished");

            ServerContext.Shutdown(reason);

            await CancellationTokenSrc.CancelAsync();

            await Task.WhenAny(Task.WhenAll(TaskContainer), Task.Delay(TimeSpan.FromSeconds(10)));

            await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));
            await ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));
            await BackupSystem.WaitForPendingBackupsAsync(TimeSpan.FromSeconds(5));

            BackupSystem.RunBackup();

            ExitEvent.Exit();

            IsRestart = isRestart;
            QuitSignal.TrySetResult(true);
        }

        /// <summary>
        /// Runs the restart logic
        /// </summary>
        public static Task RestartAsync()
        {
            return ShutdownAsync("Server is restarting", true);
        }
    }
}
