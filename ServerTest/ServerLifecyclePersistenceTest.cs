using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server;
using Server.Context;
using Server.System;
using Server.System.Vessel;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ServerTest
{
    [TestClass]
    public class ServerLifecyclePersistenceTest
    {
        [TestMethod]
        public void TestFileHandlerWriteToFileAtomicOverwriteLeavesNoTempFiles()
        {
            var directory = Path.Combine(Path.GetTempPath(), "LMPFileHandlerTest_" + Guid.NewGuid());
            Directory.CreateDirectory(directory);
            try
            {
                var path = Path.Combine(directory, "atomic.txt");

                FileHandler.WriteToFile(path, "first");
                Assert.AreEqual("first", File.ReadAllText(path));
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.tmp").Length);

                FileHandler.WriteToFile(path, "second-content");
                Assert.AreEqual("second-content", File.ReadAllText(path));
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.tmp").Length);

                var bytes = Encoding.UTF8.GetBytes("third");
                FileHandler.WriteToFile(path, bytes, bytes.Length);
                Assert.AreEqual("third", File.ReadAllText(path));
                Assert.AreEqual(0, Directory.GetFiles(directory, "*.tmp").Length);
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [TestMethod]
        public void TestSetDataDirectoryUpdatesStorePathsAndFirstResetWritesFiles()
        {
            var originalDataDirectory = ServerContext.DataDirectory;
            var directory = Path.Combine(Path.GetTempPath(), "LMPLifecycleTest_" + Guid.NewGuid());
            Directory.CreateDirectory(Path.Combine(directory, "Universe"));
            try
            {
                ServerContext.SetDataDirectory(directory);

                Assert.AreEqual(Path.Combine(directory, "Universe", "Vessels"), VesselStoreSystem.VesselsPath);
                Assert.AreEqual(Path.Combine(directory, "Universe", "Scenarios"), ScenarioSystem.ScenariosPath);

                TimeSystem.Reset();
                WarpSystem.Reset();

                Assert.IsTrue(File.Exists(Path.Combine(ServerContext.UniverseDirectory, "StartTime.txt")));
                Assert.IsTrue(File.Exists(Path.Combine(ServerContext.UniverseDirectory, "Subspace.txt")));
                Assert.IsFalse(string.IsNullOrWhiteSpace(File.ReadAllText(Path.Combine(ServerContext.UniverseDirectory, "StartTime.txt"))));
                Assert.IsFalse(string.IsNullOrWhiteSpace(File.ReadAllText(Path.Combine(ServerContext.UniverseDirectory, "Subspace.txt"))));
            }
            finally
            {
                ServerContext.SetDataDirectory(originalDataDirectory);
                WarpContext.Subspaces.Clear();
                TestCleanupHelper.CloseLunaLogWriter();
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [TestMethod]
        public void TestBuildRestartProcessStartInfoAppHostPreservesArguments()
        {
            var startupArgs = new[] { "--data-directory", @"C:\LMP Data", "--memorydiag" };

            var windowsInfo = MainServer.BuildRestartProcessStartInfo(
                @"C:\Server\Server.exe",
                new[] { @"C:\Server\Server.exe", "--data-directory", @"C:\LMP Data", "--memorydiag" },
                startupArgs);
            Assert.AreEqual(@"C:\Server\Server.exe", windowsInfo.FileName);
            CollectionAssert.AreEqual(startupArgs, windowsInfo.ArgumentList.ToArray());

            var linuxInfo = MainServer.BuildRestartProcessStartInfo(
                "./Server",
                new[] { "./Server", "--data-directory", "/data", "--memorydiag" },
                new[] { "--data-directory", "/data", "--memorydiag" });
            Assert.AreEqual("./Server", linuxInfo.FileName);
            CollectionAssert.AreEqual(new[] { "--data-directory", "/data", "--memorydiag" }, linuxInfo.ArgumentList.ToArray());
        }

        [TestMethod]
        public void TestBuildRestartProcessStartInfoDotnetPreservesAssemblyAndArguments()
        {
            var startupArgs = new[] { "--data-directory", @"C:\LMP Data", "--memorydiag" };
            var commandLineArgs = new[] { @"C:\Server\Server.dll", "--data-directory", @"C:\LMP Data", "--memorydiag" };

            var info = MainServer.BuildRestartProcessStartInfo(
                @"C:\Program Files\dotnet\dotnet.exe",
                commandLineArgs,
                startupArgs);

            Assert.AreEqual(@"C:\Program Files\dotnet\dotnet.exe", info.FileName);
            CollectionAssert.AreEqual(
                new[] { @"C:\Server\Server.dll", "--data-directory", @"C:\LMP Data", "--memorydiag" },
                info.ArgumentList.ToArray());
        }

        [TestMethod]
        public async Task TestSchedulePostDisconnectBackupDrainsPendingVesselWithoutDeadlock()
        {
            var originalDataDirectory = ServerContext.DataDirectory;
            var directory = Path.Combine(Path.GetTempPath(), "LMPPostDisconnectTest_" + Guid.NewGuid());
            Directory.CreateDirectory(Path.Combine(directory, "Universe", "Vessels"));
            try
            {
                ServerContext.SetDataDirectory(directory);
                VesselStoreSystem.CurrentVessels.Clear();
                VesselContext.RemovedVessels.Clear();

                var vesselId = Guid.NewGuid();
                var vesselText = $@"name = Backup Test
pid = {vesselId:D}
ORBIT
{{
    body = Kerbin
}}
PART
{{
    name = mk1pod
    uid = 1
}}
";
                VesselDataUpdater.RawConfigNodeInsertOrUpdate(vesselId, vesselText);

                var backupTask = BackupSystem.SchedulePostDisconnectBackupAsync();
                var completed = await Task.WhenAny(backupTask, Task.Delay(TimeSpan.FromSeconds(2)));
                Assert.IsTrue(completed == backupTask, "Post-disconnect backup should complete quickly without self-deadlocking on pending updates");

                var vesselPath = Path.Combine(VesselStoreSystem.VesselsPath, $"{vesselId}.txt");
                Assert.IsTrue(File.Exists(vesselPath), "Pending vessel should be persisted before the post-disconnect backup completes");

                VesselStoreSystem.CurrentVessels.Clear();
                VesselStoreSystem.LoadExistingVessels();
                Assert.IsTrue(VesselStoreSystem.CurrentVessels.ContainsKey(vesselId), "Persisted vessel should be recoverable after reload");
            }
            finally
            {
                ServerContext.SetDataDirectory(originalDataDirectory);
                VesselStoreSystem.CurrentVessels.Clear();
                VesselContext.RemovedVessels.Clear();
                TestCleanupHelper.CloseLunaLogWriter();
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }
    }
}
