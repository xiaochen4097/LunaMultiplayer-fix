using LmpCommon.Enums;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Server;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Client;
using Server.Message;
using Server.System;
using Server.Context;
using Server.System.Vessel;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ServerTest
{
    [TestClass]
    public class VesselStoreSystemTest
    {
        private Guid _vessel1 = Guid.NewGuid();
        private string _originalDataDirectory;
        private static readonly string XmlExamplePath = Path.Combine(Directory.GetCurrentDirectory(), "XmlExampleFiles", "Vessel.txt");

        [TestInitialize]
        public void Setup()
        {
            _originalDataDirectory = ServerContext.DataDirectory;

            // Set up a mock universe directory
            ServerContext.SetDataDirectory(Path.Combine(Path.GetTempPath(), "LMPTestData_" + Guid.NewGuid()));
            if (!Directory.Exists(ServerContext.UniverseDirectory))
                Directory.CreateDirectory(ServerContext.UniverseDirectory);
            
            VesselStoreSystem.VesselsPath = Path.Combine(ServerContext.UniverseDirectory, "Vessels");
            if (!Directory.Exists(VesselStoreSystem.VesselsPath))
                Directory.CreateDirectory(VesselStoreSystem.VesselsPath);

            VesselStoreSystem.CurrentVessels.Clear();
            VesselContext.RemovedVessels.Clear();
        }

        [TestCleanup]
        public void Cleanup()
        {
            var testDataDirectory = ServerContext.DataDirectory;
            TestCleanupHelper.CloseLunaLogWriter();
            VesselStoreSystem.CurrentVessels.Clear();
            VesselContext.RemovedVessels.Clear();
            ServerContext.SetDataDirectory(_originalDataDirectory);
            if (Directory.Exists(testDataDirectory))
                Directory.Delete(testDataDirectory, true);
        }

        private string GetValidVesselData(Guid id)
        {
            var content = File.ReadAllText(XmlExamplePath);
            return Regex.Replace(content, @"(?m)^pid\s*=.*$", "pid = " + id.ToString("D"));
        }

        private static string GetMinimalVesselData(Guid id)
        {
            return $@"name = Minimal Vessel
type = Ship
pid = {id:D}
ORBIT
{{
    body = Kerbin
    IDENT = Squad/Kerbin
    REF = 1
    INC = 0
    ECC = 0
    SMA = 100000
    LAN = 0
    LPE = 0
    MNA = 0
    EPH = 0
}}
PART
{{
    name = mk1pod
    uid = 12345
    MODULE
    {{
        name = ModuleCommand
    }}
    RESOURCE
    {{
        name = ElectricCharge
        amount = 50
        maxAmount = 50
    }}
}}
";
        }

        [TestMethod]
        public void TestStoreAndRetrieveVessel()
        {
            var vesselData = GetValidVesselData(_vessel1);
            
            // Add to dictionary and backup to file
            VesselStoreSystem.CurrentVessels.TryAdd(_vessel1, new Server.System.Vessel.Classes.Vessel(vesselData));
            VesselStoreSystem.BackupVessels();
            
            // Check file exists
            var expectedPath = Path.Combine(VesselStoreSystem.VesselsPath, _vessel1 + ".txt");
            Assert.IsTrue(File.Exists(expectedPath), "Vessel file should be created");
            
            // Retrieve vessel
            var retrievedData = VesselStoreSystem.GetVesselInConfigNodeFormat(_vessel1);
            Assert.IsNotNull(retrievedData);
        }

        [TestMethod]
        public void TestRemoveVessel()
        {
            var vesselData = GetValidVesselData(_vessel1);
            VesselStoreSystem.CurrentVessels.TryAdd(_vessel1, new Server.System.Vessel.Classes.Vessel(vesselData));
            VesselStoreSystem.BackupVessels();
            
            VesselStoreSystem.RemoveVessel(_vessel1);
            
            // We need to wait a bit as RemoveVessel runs FileDelete in a Task.Run
            System.Threading.Thread.Sleep(200);

            var expectedPath = Path.Combine(VesselStoreSystem.VesselsPath, _vessel1 + ".txt");
            Assert.IsFalse(File.Exists(expectedPath), "Vessel file should be deleted");
            Assert.IsFalse(VesselStoreSystem.VesselExists(_vessel1), "Vessel should be removed from dictionary");
        }

        [TestMethod]
        public async Task TestRawConfigNodeInsertOrUpdatePersistsImmediatelyAndSurvivesRestart()
        {
            var vesselId = Guid.NewGuid();
            var vesselData = GetValidVesselData(vesselId);
            var expectedName = new Server.System.Vessel.Classes.Vessel(vesselData).Fields.GetSingle("name")?.Value;

            VesselDataUpdater.RawConfigNodeInsertOrUpdate(vesselId, vesselData);
            await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

            var vesselPath = Path.Combine(VesselStoreSystem.VesselsPath, $"{vesselId}.txt");
            Assert.IsTrue(File.Exists(vesselPath), "New vessel should be persisted immediately without waiting for periodic backup");

            VesselStoreSystem.CurrentVessels.Clear();
            VesselStoreSystem.LoadExistingVessels();

            Assert.IsTrue(VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var loaded), "Vessel should be restored after reload");
            Assert.AreEqual(expectedName, loaded.Fields.GetSingle("name")?.Value);
        }

        [TestMethod]
        public async Task TestMissingOptionalNodesAndOuterBracesRoundTripThroughRestart()
        {
            var plainId = Guid.NewGuid();
            var bracedId = Guid.NewGuid();
            var minimalData = GetMinimalVesselData(plainId);
            var bracedData = "{\n" + minimalData.Replace(plainId.ToString("D"), bracedId.ToString("D")) + "\n}";

            VesselDataUpdater.RawConfigNodeInsertOrUpdate(plainId, minimalData);
            VesselDataUpdater.RawConfigNodeInsertOrUpdate(bracedId, bracedData);
            await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

            Assert.IsTrue(File.Exists(Path.Combine(VesselStoreSystem.VesselsPath, $"{plainId}.txt")));
            Assert.IsTrue(File.Exists(Path.Combine(VesselStoreSystem.VesselsPath, $"{bracedId}.txt")));

            VesselStoreSystem.CurrentVessels.Clear();
            VesselStoreSystem.LoadExistingVessels();

            Assert.IsTrue(VesselStoreSystem.CurrentVessels.TryGetValue(plainId, out var plainVessel));
            Assert.IsTrue(VesselStoreSystem.CurrentVessels.TryGetValue(bracedId, out var bracedVessel));

            foreach (var vessel in new[] { plainVessel, bracedVessel })
            {
                Assert.AreEqual("Minimal Vessel", vessel.Fields.GetSingle("name")?.Value);
                Assert.AreEqual("Kerbin", vessel.Orbit.GetSingle("body")?.Value);
                Assert.IsNull(vessel.Discovery);
                Assert.IsNull(vessel.FlightPlan);
                Assert.IsNull(vessel.CtrlState);
                Assert.IsNull(vessel.VesselModules);
                Assert.IsNotNull(vessel.ActionGroups);
                Assert.AreEqual(0, vessel.ActionGroups.GetAll().Count());
                Assert.IsNotNull(vessel.GetPart(12345));
                Assert.IsNull(vessel.GetPart(999999));
            }
        }

        [TestMethod]
        public void TestLoadExistingVesselsSkipsCorruptZeroByteFile()
        {
            var validId = Guid.NewGuid();
            var corruptId = Guid.NewGuid();
            var validData = GetValidVesselData(validId);
            FileHandler.WriteToFile(Path.Combine(VesselStoreSystem.VesselsPath, $"{validId}.txt"), validData);
            File.WriteAllBytes(Path.Combine(VesselStoreSystem.VesselsPath, $"{corruptId}.txt"), Array.Empty<byte>());

            VesselStoreSystem.LoadExistingVessels();

            Assert.IsTrue(VesselStoreSystem.CurrentVessels.ContainsKey(validId), "Valid vessel should still be loaded");
            Assert.IsFalse(VesselStoreSystem.CurrentVessels.ContainsKey(corruptId), "Corrupt vessel should be skipped");
        }

        [TestMethod]
        public async Task TestRemoveThenReinsertSameGuidKeepsNewVesselFile()
        {
            var vesselId = Guid.NewGuid();
            var vesselData = GetValidVesselData(vesselId);

            VesselDataUpdater.RawConfigNodeInsertOrUpdate(vesselId, vesselData);
            await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

            VesselStoreSystem.RemoveVessel(vesselId);
            VesselDataUpdater.RawConfigNodeInsertOrUpdate(vesselId, vesselData);
            await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

            var vesselPath = Path.Combine(VesselStoreSystem.VesselsPath, $"{vesselId}.txt");
            Assert.IsTrue(File.Exists(vesselPath), "Delayed deletion must not remove a re-created vessel file");

            VesselStoreSystem.CurrentVessels.Clear();
            VesselStoreSystem.LoadExistingVessels();
            Assert.IsTrue(VesselStoreSystem.CurrentVessels.ContainsKey(vesselId), "Re-created vessel should load after restart");
        }

        [TestMethod]
        public async Task TestConcurrentUpdatesBackupsAndReadsAreThreadSafe()
        {
            var vesselIds = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
            foreach (var id in vesselIds)
            {
                VesselDataUpdater.RawConfigNodeInsertOrUpdate(id, GetValidVesselData(id));
            }
            await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

            var errors = new ConcurrentQueue<Exception>();
            var workers = new List<Thread>();
            for (var worker = 0; worker < 4; worker++)
            {
                var workerIndex = worker;
                var thread = new Thread(() =>
                {
                    try
                    {
                        for (var iteration = 0; iteration < 20; iteration++)
                        {
                            var vesselId = vesselIds[(workerIndex + iteration) % vesselIds.Length];

                            var position = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselPositionMsgData>();
                            position.VesselId = vesselId;
                            position.GameTime = iteration;
                            position.BodyName = "Kerbin";
                            position.HeightFromTerrain = 100;
                            position.LatLonAlt[0] = -0.1;
                            position.LatLonAlt[1] = 74.5;
                            position.LatLonAlt[2] = 100000;
                            position.NormalVector[1] = 1;
                            position.SrfRelRotation[3] = 1;
                            position.Orbit[2] = 100000;
                            VesselDataUpdater.WritePositionDataToFile(position);

                            var update = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselUpdateMsgData>();
                            update.VesselId = vesselId;
                            update.GameTime = iteration;
                            update.Name = $"Updated {iteration}";
                            update.Type = "Ship";
                            update.Situation = "Orbiting";
                            update.LandedAt = "Kerbin";
                            update.DisplayLandedAt = "Kerbin";
                            update.AutoCleanReason = string.Empty;
                            update.BodyName = "Kerbin";
                            VesselDataUpdater.WriteUpdateDataToFile(update);

                            VesselStoreSystem.GetVesselInConfigNodeFormat(vesselId);
                            if (iteration % 3 == 0)
                                VesselStoreSystem.BackupVessels();
                        }
                    }
                    catch (Exception e)
                    {
                        errors.Enqueue(e);
                    }
                }) { IsBackground = true };
                workers.Add(thread);
            }

            var backupThread = new Thread(() =>
            {
                try
                {
                    for (var i = 0; i < 30; i++)
                    {
                        VesselStoreSystem.BackupVessels();
                        Thread.Sleep(1);
                    }
                }
                catch (Exception e)
                {
                    errors.Enqueue(e);
                }
            }) { IsBackground = true };
            workers.Add(backupThread);

            foreach (var thread in workers)
                thread.Start();
            foreach (var thread in workers)
                Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)), "Concurrent stress worker timed out");

            await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));
            Assert.AreEqual(0, errors.Count, string.Join(Environment.NewLine, errors.Select(e => e.ToString())));

            VesselStoreSystem.BackupVessels();
            foreach (var id in vesselIds)
            {
                var path = Path.Combine(VesselStoreSystem.VesselsPath, $"{id}.txt");
                Assert.IsTrue(File.Exists(path), $"Vessel file missing after stress test: {id}");
                var reparsed = new Server.System.Vessel.Classes.Vessel(File.ReadAllText(path));
                Assert.IsNotNull(reparsed);
                Assert.AreEqual(id.ToString("D"), reparsed.Fields.GetSingle("pid")?.Value);
            }
        }

        [TestMethod]
        public async Task TestHandleVesselsSyncResetsPooledProtoMessageFields()
        {
            var vesselId = Guid.NewGuid();
            VesselStoreSystem.CurrentVessels[vesselId] = new Server.System.Vessel.Classes.Vessel(GetValidVesselData(vesselId));

            var dirtyData = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselProtoMsgData>();
            dirtyData.GameTime = 12345.5;
            dirtyData.ForceReload = true;
            dirtyData.Reason = "old";
            var dirtyMessage = ServerContext.ServerMessageFactory.CreateNew<VesselSrvMsg>(dirtyData);
            dirtyMessage.Recycle();

            var client = new ClientStructure(null) { ConnectionStatus = ConnectionStatus.Disconnected };
            if (client.SendThread is Task<Task> outerSendTask)
                await Task.WhenAny(outerSendTask.Unwrap(), Task.Delay(TimeSpan.FromSeconds(5)));

            var syncData = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselSyncMsgData>();
            syncData.VesselsCount = 0;
            var clientMessage = ServerContext.ClientMessageFactory.CreateNew<VesselCliMsg>(syncData);

            new VesselMsgReader().HandleMessage(client, clientMessage);

            Assert.IsTrue(client.SendMessageQueue.TryDequeue(out var sentMessage), "Expected a vessel proto message to be queued");
            var protoData = sentMessage.Data as VesselProtoMsgData;
            Assert.IsNotNull(protoData);
            Assert.AreEqual(0, protoData.GameTime);
            Assert.IsFalse(protoData.ForceReload);
            Assert.IsNull(protoData.Reason);
            Assert.AreEqual(vesselId, protoData.VesselId);
            Assert.IsTrue(protoData.NumBytes > 0);
        }
    }
}
