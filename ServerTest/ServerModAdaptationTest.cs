using LmpCommon.Enums;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Scenario;
using LmpCommon.Message.Data.Settings;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Server;
using LmpCommon.ModFile.Structure;
using LmpCommon.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Client;
using Server.Context;
using Server.Message;
using Server.Plugin;
using Server.Settings.Definition;
using Server.Settings.Structures;
using Server.System;
using Server.System.Scenario;
using Server.System.Vessel;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ServerTest
{
    [TestClass]
    public class ServerModAdaptationTest
    {
        private string _originalDataDirectory;
        private string _tempDirectory;
        private List<string> _originalIgnoredScenarios;

        [TestInitialize]
        public void Setup()
        {
            _originalDataDirectory = ServerContext.DataDirectory;
            _tempDirectory = Path.Combine(Path.GetTempPath(), "LMPModAdapt_" + Guid.NewGuid().ToString("N"));
            ServerContext.SetDataDirectory(_tempDirectory);
            Directory.CreateDirectory(ServerContext.ConfigDirectory);
            Directory.CreateDirectory(ServerContext.UniverseDirectory);
            Directory.CreateDirectory(ScenarioSystem.ScenariosPath);
            Directory.CreateDirectory(Path.Combine(ServerContext.UniverseDirectory, "Vessels"));
            ScenarioStoreSystem.Clear();
            VesselStoreSystem.CurrentVessels.Clear();
            VesselContext.RemovedVessels.Clear();

            _originalIgnoredScenarios = GeneralSettings.SettingsStore.IgnoredScenarios != null
                ? new List<string>(GeneralSettings.SettingsStore.IgnoredScenarios)
                : null;
        }

        [TestCleanup]
        public void Cleanup()
        {
            ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            GeneralSettings.SettingsStore.IgnoredScenarios = _originalIgnoredScenarios;
            ScenarioStoreSystem.Clear();
            VesselStoreSystem.CurrentVessels.Clear();
            VesselContext.RemovedVessels.Clear();
            TestCleanupHelper.CloseLunaLogWriter();
            ServerContext.SetDataDirectory(_originalDataDirectory);
            if (Directory.Exists(_tempDirectory))
                Directory.Delete(_tempDirectory, true);
        }

        private static string CreateMultiInstanceModVesselText(Guid vesselId)
        {
            return $@"pid = {vesselId:N}
name = RSS-RO Test Rocket
type = Ship
sit = ORBITING
landed = False
ORBIT
{{
	SMA = 6671000
	ECC = 0.001
	INC = 28.5
	LPE = 0
	LAN = 0
	MNA = 0
	EPH = 0
	REF = 3
	IDENT = Earth
}}
PART
{{
	name = ROTank
	uid = 1001
	mid = 1001
	MODULE
	{{
		name = ModuleB9PartSwitch
		moduleID = meshSwitch
		currentSubtype = VariantA
	}}
	MODULE
	{{
		name = ModuleB9PartSwitch
		moduleID = tankSwitch
		currentSubtype = KeroseneLOX
	}}
	MODULE
	{{
		name = ModuleB9PartSwitch
		moduleID = paintSwitch
		currentSubtype = White
	}}
	RESOURCE
	{{
		name = Kerosene
		amount = 500
		maxAmount = 1000
		flowState = True
	}}
	RESOURCE
	{{
		name = LqdOxygen
		amount = 800
		maxAmount = 1600
		flowState = True
	}}
	AXISGROUPS
	{{
		axisGroup = Pitch
	}}
	TWEAKSCALE_CUSTOM
	{{
		scaleFactor = 2.5
	}}
}}
ACTIONGROUPS
{{
	Stage = False, 0
}}
COMET
{{
	cometType = Short
}}
MOD_VESSEL_EXTRA
{{
	customKey = preservedValue
}}";
        }

        [TestMethod]
        public void TestVesselAndPartPreserveUnknownModExtraNodes()
        {
            var vesselId = Guid.NewGuid();
            var vessel = new Server.System.Vessel.Classes.Vessel(CreateMultiInstanceModVesselText(vesselId));

            var roundTrippedText = vessel.ToString();
            StringAssert.Contains(roundTrippedText, "AXISGROUPS");
            StringAssert.Contains(roundTrippedText, "axisGroup = Pitch");
            StringAssert.Contains(roundTrippedText, "TWEAKSCALE_CUSTOM");
            StringAssert.Contains(roundTrippedText, "scaleFactor = 2.5");
            StringAssert.Contains(roundTrippedText, "COMET");
            StringAssert.Contains(roundTrippedText, "cometType = Short");
            StringAssert.Contains(roundTrippedText, "MOD_VESSEL_EXTRA");
            StringAssert.Contains(roundTrippedText, "customKey = preservedValue");

            // Re-parse serialized output to verify valid ConfigNode structure on second round-trip.
            var reparsed = new Server.System.Vessel.Classes.Vessel(roundTrippedText);
            Assert.AreEqual(2, reparsed.ExtraNodes.Count);
            Assert.AreEqual(2, reparsed.GetPart(1001).ExtraNodes.Count);
        }

        [TestMethod]
        public async Task TestPartSyncMultiInstanceModuleIndexAndUiStringSync()
        {
            var vesselId = Guid.NewGuid();
            var vessel = new Server.System.Vessel.Classes.Vessel(CreateMultiInstanceModVesselText(vesselId));
            VesselStoreSystem.CurrentVessels[vesselId] = vessel;

            // Update ModuleIndex=1 via PartSyncField (String)
            var fieldMsg = ServerContext.ClientMessageFactory.CreateNewMessageData<VesselPartSyncFieldMsgData>();
            fieldMsg.VesselId = vesselId;
            fieldMsg.PartFlightId = 1001;
            fieldMsg.ModuleName = "ModuleB9PartSwitch";
            fieldMsg.ModuleIndex = 1;
            fieldMsg.FieldName = "currentSubtype";
            fieldMsg.FieldType = PartSyncFieldType.String;
            fieldMsg.StrValue = "Hydrolox";

            VesselDataUpdater.WritePartSyncFieldDataToFile(fieldMsg);

            // Mutate pooled message immediately to prove updater snapshotted values synchronously.
            fieldMsg.StrValue = "CORRUPTED_AFTER_RELAY";

            // Update ModuleIndex=2 via PartSyncUiField (String)
            var uiMsg = ServerContext.ClientMessageFactory.CreateNewMessageData<VesselPartSyncUiFieldMsgData>();
            uiMsg.VesselId = vesselId;
            uiMsg.PartFlightId = 1001;
            uiMsg.ModuleName = "ModuleB9PartSwitch";
            uiMsg.ModuleIndex = 2;
            uiMsg.FieldName = "currentSubtype";
            uiMsg.FieldType = PartSyncFieldType.String;
            uiMsg.StrValue = "Black";

            VesselDataUpdater.WritePartSyncUiFieldDataToFile(uiMsg);
            uiMsg.StrValue = "CORRUPTED_UI";

            await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

            var part = VesselStoreSystem.CurrentVessels[vesselId].GetPart(1001);
            Assert.AreEqual("VariantA", part.GetModule("ModuleB9PartSwitch", 0).GetValue("currentSubtype").Value);
            Assert.AreEqual("Hydrolox", part.GetModule("ModuleB9PartSwitch", 1).GetValue("currentSubtype").Value);
            Assert.AreEqual("Black", part.GetModule("ModuleB9PartSwitch", 2).GetValue("currentSubtype").Value);
            Assert.IsNull(part.GetModule("ModuleB9PartSwitch", 3));
        }

        [TestMethod]
        public async Task TestVesselResourceDataUpdaterRespectsResourcesCountAndIgnoresStalePoolTail()
        {
            var vesselId = Guid.NewGuid();
            var vessel = new Server.System.Vessel.Classes.Vessel(CreateMultiInstanceModVesselText(vesselId));
            VesselStoreSystem.CurrentVessels[vesselId] = vessel;

            var resMsg = ServerContext.ClientMessageFactory.CreateNewMessageData<VesselResourceMsgData>();
            resMsg.VesselId = vesselId;
            resMsg.ResourcesCount = 1;
            resMsg.Resources = new[]
            {
                new VesselResourceInfo { PartFlightId = 1001, ResourceName = "Kerosene", Amount = 321.5, FlowState = false },
                // Stale pooled tail entry beyond ResourcesCount that must NOT overwrite LqdOxygen
                new VesselResourceInfo { PartFlightId = 1001, ResourceName = "LqdOxygen", Amount = 0.0, FlowState = false }
            };

            VesselDataUpdater.WriteResourceDataToFile(resMsg);

            // Mutate pooled entry immediately after scheduling to verify synchronous snapshot.
            resMsg.Resources[0].Amount = 99999;

            await VesselDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

            var part = VesselStoreSystem.CurrentVessels[vesselId].GetPart(1001);
            Assert.AreEqual("321.5", part.Resources.GetSingle("Kerosene").Value.GetValue("amount").Value);
            Assert.AreEqual("False", part.Resources.GetSingle("Kerosene").Value.GetValue("flowState").Value);
            Assert.AreEqual("800", part.Resources.GetSingle("LqdOxygen").Value.GetValue("amount").Value);
            Assert.AreEqual("True", part.Resources.GetSingle("LqdOxygen").Value.GetValue("flowState").Value);
        }

        [TestMethod]
        public async Task TestThirdPartyModScenarioLosslessPassthroughWithJsonBraces()
        {
            const string modScenarioName = "CustomJsonModScenario";
            const string rawScenarioPayload = "name = CustomJsonModScenario\nscene = 7, 8, 5\nrepoJSON = {\"vessels\":{\"v1\":{\"ec\":42.5,\"tags\":[\"rss\",\"ro\"]}}}";
            var wrappedPayload = "{\n" + rawScenarioPayload + "\n}";

            ScenarioDataUpdater.RawConfigNodeInsertOrUpdate(modScenarioName, wrappedPayload);
            await ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

            var retrieved = ScenarioStoreSystem.GetScenarioInConfigNodeFormat(modScenarioName);
            Assert.AreEqual(rawScenarioPayload, retrieved);

            // Backup to disk, clear memory, reload, and verify exact lossless round-trip.
            ScenarioStoreSystem.BackupScenarios();
            var savedFile = Path.Combine(ScenarioSystem.ScenariosPath, modScenarioName + ScenarioSystem.ScenarioFileFormat);
            Assert.IsTrue(File.Exists(savedFile));
            Assert.AreEqual(rawScenarioPayload, File.ReadAllText(savedFile));

            ScenarioStoreSystem.Clear();
            ScenarioStoreSystem.LoadExistingScenarios(false);

            var reloaded = ScenarioStoreSystem.GetScenarioInConfigNodeFormat(modScenarioName);
            Assert.AreEqual(rawScenarioPayload, reloaded);
        }

        [TestMethod]
        public async Task TestConfiguredIgnoredScenariosFiltersSendReceiveAndSettingsReply()
        {
            // Default settings should include LastKSC for RSS/KSCSwitcher multi-launchsite independence.
            var defaults = new GeneralSettingsDefinition();
            Assert.IsTrue(defaults.IgnoredScenarios.Contains("LastKSC", StringComparer.OrdinalIgnoreCase));

            GeneralSettings.SettingsStore.IgnoredScenarios = new List<string> { "LastKSC", "ToolbarController" };

            var lastKscBytes = Encoding.UTF8.GetBytes("name = LastKSC\nLastLaunchSite = cn_jiuquan");
            var allowedBytes = Encoding.UTF8.GetBytes("name = AllowedModScenario\nflag = true");

            var incoming = ServerContext.ClientMessageFactory.CreateNewMessageData<ScenarioDataMsgData>();
            incoming.ScenarioCount = 2;
            incoming.ScenariosData = new[]
            {
                new ScenarioInfo { Module = "lastksc", Data = lastKscBytes, NumBytes = lastKscBytes.Length },
                new ScenarioInfo { Module = "AllowedModScenario", Data = allowedBytes, NumBytes = allowedBytes.Length }
            };

            var client = new ClientStructure(null)
            {
                PlayerName = "RssPlayer",
                ConnectionStatus = ConnectionStatus.Disconnected
            };

            ScenarioSystem.ParseReceivedScenarioData(client, incoming);
            await ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

            Assert.IsFalse(ScenarioStoreSystem.CurrentScenarios.ContainsKey("lastksc"));
            Assert.IsFalse(ScenarioStoreSystem.CurrentScenarios.ContainsKey("LastKSC"));
            Assert.IsTrue(ScenarioStoreSystem.CurrentScenarios.ContainsKey("AllowedModScenario"));

            // Also verify SendScenarioModules filters out pre-existing ignored entries on disk/store.
            ScenarioStoreSystem.RawScenarios["LastKSC"] = "name = LastKSC\nLastLaunchSite = us_cape_canaveral";
            ScenarioStoreSystem.CurrentScenarios["LastKSC"] = ScenarioStoreSystem.TryParseScenarioConfigNode("LastKSC", ScenarioStoreSystem.RawScenarios["LastKSC"]);

            ScenarioSystem.SendScenarioModules(client);
            Assert.IsTrue(client.SendMessageQueue.TryDequeue(out var scenarioMsg));
            var sentScenarios = (ScenarioDataMsgData)scenarioMsg.Data;
            Assert.IsFalse(sentScenarios.ScenariosData.Any(s => string.Equals(s.Module, "LastKSC", StringComparison.OrdinalIgnoreCase)));
            Assert.IsTrue(sentScenarios.ScenariosData.Any(s => string.Equals(s.Module, "AllowedModScenario", StringComparison.OrdinalIgnoreCase)));

            // Verify SettingsMsgReader sends IgnoredScenarios to the client.
            var settingsReq = ServerContext.ClientMessageFactory.CreateNew<SettingsCliMsg>(
                ServerContext.ClientMessageFactory.CreateNewMessageData<SettingsRequestMsgData>());
            new SettingsMsgReader().HandleMessage(client, settingsReq);

            Assert.IsTrue(client.SendMessageQueue.TryDequeue(out var settingsMsg));
            var settingsReply = (SettingsReplyMsgData)settingsMsg.Data;
            CollectionAssert.AreEquivalent(new[] { "LastKSC", "ToolbarController" }, settingsReply.IgnoredScenarios);
        }

        [TestMethod]
        public void TestLmpModInterfaceExecutesOutsideLockAndIsolatesExceptions()
        {
            const string reentrantMod = "TestReentrantMod_" + nameof(TestLmpModInterfaceExecutesOutsideLockAndIsolatesExceptions);
            const string throwingMod = "TestThrowingMod_" + nameof(TestLmpModInterfaceExecutesOutsideLockAndIsolatesExceptions);
            var callbackRan = false;

            try
            {
                Assert.IsTrue(LmpModInterface.RegisterModHandler(reentrantMod, (c, payload, len) =>
                {
                    callbackRan = true;
                    // Calling UnregisterModHandler inside the callback would deadlock if EventLock were held across invocation
                    // on a non-reentrant lock or block concurrent threads; verifies clean reentrant unregistration.
                    Assert.IsTrue(LmpModInterface.UnregisterModHandler(reentrantMod));
                }));

                Assert.IsTrue(LmpModInterface.RegisterModHandler(throwingMod, (c, payload, len) =>
                {
                    throw new InvalidOperationException("Simulated faulty mod handler");
                }));

                LmpModInterface.OnModMessageReceived(null, reentrantMod, new byte[] { 1, 2 }, 2);
                Assert.IsTrue(callbackRan);
                Assert.IsFalse(LmpModInterface.HasModHandler(reentrantMod));

                // Must not throw out of OnModMessageReceived
                LmpModInterface.OnModMessageReceived(null, throwingMod, new byte[] { 3 }, 1);
            }
            finally
            {
                LmpModInterface.UnregisterModHandler(reentrantMod);
                LmpModInterface.UnregisterModHandler(throwingMod);
            }
        }

        [TestMethod]
        public void TestModFileSystemNormalizesPathsAndCachesAllowedParts()
        {
            var modCtrl = new ModControlStructure
            {
                MandatoryPlugins = new List<DllFile>
                {
                    new DllFile { FilePath = @"RealFuels\Plugins\RealFuels.dll", Sha = "ABCDEF" }
                },
                AllowedParts = new List<string> { "ROTank", "RO-F1Engine" }
            };
            File.WriteAllText(ServerContext.ModFilePath, LunaXmlSerializer.SerializeToXml(modCtrl));

            ModFileSystem.LoadModFile();

            Assert.AreEqual("RealFuels/Plugins/RealFuels.dll", ModFileSystem.ModControl.MandatoryPlugins[0].FilePath);
            Assert.IsTrue(ModFileSystem.IsPartAllowed("ROTank"));
            Assert.IsTrue(ModFileSystem.IsPartAllowed("RO-F1Engine"));
            Assert.IsFalse(ModFileSystem.IsPartAllowed("BannedModPart"));
        }
    }
}
