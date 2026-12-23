using LmpCommon.Enums;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Data.Warp;
using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Client;
using Server.Command.Command;
using Server.Context;
using Server.System;
using Server.System.Scenario;
using Server.System.Vessel.Classes;
using Server.Web.Structures;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ServerTest
{
    [TestClass]
    public class ServerBugFixesTest
    {
        private static Vessel CreateVessel(string landed, string landedAt)
        {
            var lines = new List<string>();
            if (landed != null)
                lines.Add($"landed = {landed}");
            if (landedAt != null)
                lines.Add($"landedAt = {landedAt}");
            lines.Add("ORBIT");
            lines.Add("{");
            lines.Add("    body = Kerbin");
            lines.Add("}");

            return new Vessel(string.Join(Environment.NewLine, lines));
        }

        [TestMethod]
        public void TestNukeCommandDoesNotDeleteNonLandedVesselsAtLaunchPadOrRunway()
        {
            Assert.IsTrue(NukeCommand.ShouldNukeVessel(CreateVessel("True", "KSC")));
            Assert.IsTrue(NukeCommand.ShouldNukeVessel(CreateVessel("true", "Runway")));
            Assert.IsTrue(NukeCommand.ShouldNukeVessel(CreateVessel("TRUE", "LaunchPad")));
            Assert.IsTrue(NukeCommand.ShouldNukeVessel(CreateVessel("true", "KSC Runway")));

            Assert.IsFalse(NukeCommand.ShouldNukeVessel(CreateVessel("False", "LaunchPad")));
            Assert.IsFalse(NukeCommand.ShouldNukeVessel(CreateVessel("false", "Runway")));
            Assert.IsFalse(NukeCommand.ShouldNukeVessel(CreateVessel("True", "Kerbin")));
            Assert.IsFalse(NukeCommand.ShouldNukeVessel(CreateVessel(null, "LaunchPad")));
            Assert.IsFalse(NukeCommand.ShouldNukeVessel(CreateVessel("True", null)));
            Assert.IsFalse(NukeCommand.ShouldNukeVessel(null));
        }

        [TestMethod]
        public void TestVesselInfoHandlesMissingOptionalFieldsAndPopulatesSituation()
        {
            var examplePath = Path.Combine(Directory.GetCurrentDirectory(), "XmlExampleFiles", "Vessel.txt");
            var exampleInfo = new VesselInfo(new Vessel(File.ReadAllText(examplePath)));

            Assert.AreEqual("Aeris 3A", exampleInfo.Name);
            Assert.AreEqual("Plane", exampleInfo.Type);
            Assert.AreEqual("LANDED", exampleInfo.Situation);
            Assert.AreEqual(Guid.Parse("4e499e01-b848-45ac-9f4e-c621870a6869"), exampleInfo.Id);
            Assert.AreEqual(0d, exampleInfo.DistanceTravelled);

            var id = Guid.NewGuid();
            var minimalText = $@"pid = {id:D}
name = Minimal Vessel
type = Ship
sit = ORBITING
ORBIT
{{
    body = Kerbin
}}
";
            var minimalInfo = new VesselInfo(new Vessel(minimalText));

            Assert.AreEqual(id, minimalInfo.Id);
            Assert.AreEqual("Minimal Vessel", minimalInfo.Name);
            Assert.AreEqual("Ship", minimalInfo.Type);
            Assert.AreEqual("ORBITING", minimalInfo.Situation);
            Assert.AreEqual("Kerbin", minimalInfo.ReferenceBodyName);
        }

        [TestMethod]
        public void TestKerbalAndScreenshotPathValidationRejectsTraversal()
        {
            Assert.IsTrue(ScreenshotSystem.IsSafeFolderName("Player1"));
            Assert.IsTrue(ScreenshotSystem.IsSafeFolderName("Player One"));
            Assert.IsFalse(ScreenshotSystem.IsSafeFolderName(null));
            Assert.IsFalse(ScreenshotSystem.IsSafeFolderName(""));
            Assert.IsFalse(ScreenshotSystem.IsSafeFolderName("   "));
            Assert.IsFalse(ScreenshotSystem.IsSafeFolderName("."));
            Assert.IsFalse(ScreenshotSystem.IsSafeFolderName(".."));
            Assert.IsFalse(ScreenshotSystem.IsSafeFolderName("../Evil"));
            Assert.IsFalse(ScreenshotSystem.IsSafeFolderName("..\\Evil"));
            Assert.IsFalse(ScreenshotSystem.IsSafeFolderName("a/b"));
            Assert.IsFalse(ScreenshotSystem.IsSafeFolderName("a\\b"));

            Assert.IsTrue(KerbalSystem.IsSafeKerbalName("Jebediah Kerman"));
            Assert.IsTrue(KerbalSystem.IsSafeKerbalName("Bill Kerman"));
            Assert.IsFalse(KerbalSystem.IsSafeKerbalName(null));
            Assert.IsFalse(KerbalSystem.IsSafeKerbalName(""));
            Assert.IsFalse(KerbalSystem.IsSafeKerbalName("   "));
            Assert.IsFalse(KerbalSystem.IsSafeKerbalName("."));
            Assert.IsFalse(KerbalSystem.IsSafeKerbalName(".."));
            Assert.IsFalse(KerbalSystem.IsSafeKerbalName("../Evil"));
            Assert.IsFalse(KerbalSystem.IsSafeKerbalName("..\\Evil"));
            Assert.IsFalse(KerbalSystem.IsSafeKerbalName("a/b"));
            Assert.IsFalse(KerbalSystem.IsSafeKerbalName("a\\b"));
        }

        [TestMethod]
        public async Task TestWarpSystemReceiverIgnoresUnknownSubspaceWithoutThrowing()
        {
            var client = new ClientStructure(null)
            {
                PlayerName = "Player1",
                ConnectionStatus = ConnectionStatus.Disconnected,
                Subspace = 0
            };
            if (client.SendThread is Task<Task> outerSendTask)
                await Task.WhenAny(outerSendTask.Unwrap(), Task.Delay(TimeSpan.FromSeconds(5)));

            var receiver = new WarpSystemReceiver();
            var message = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpChangeSubspaceMsgData>();
            message.PlayerName = client.PlayerName;
            message.Subspace = 987654;

            receiver.HandleChangeSubspace(client, message);
            Assert.AreEqual(0, client.Subspace);
        }

        [TestMethod]
        public async Task TestScenarioUpdatersHandleMissingNodesSafely()
        {
            try
            {
                ScenarioStoreSystem.CurrentScenarios["ScenarioUpgradeableFacilities"] =
                    new ConfigNode("name = ScenarioUpgradeableFacilities") { Name = "ScenarioUpgradeableFacilities" };
                ScenarioStoreSystem.CurrentScenarios["ScenarioDestructibles"] =
                    new ConfigNode("name = ScenarioDestructibles") { Name = "ScenarioDestructibles" };
                ScenarioStoreSystem.CurrentScenarios["ResearchAndDevelopment"] =
                    new ConfigNode("Tech\n{\n    id = known\n    part = old\n}\nTech\n{\n    part = orphan\n}") { Name = "ResearchAndDevelopment" };

                ScenarioDataUpdater.WriteFacilityLevelDataToFile("missingFacility", 2f);
                ScenarioDataUpdater.WriteRepairedDestroyedDataToFile("missingFacility", true);

                var partPurchase = ServerContext.ServerMessageFactory.CreateNewMessageData<ShareProgressPartPurchaseMsgData>();
                partPurchase.TechId = "unknown";
                partPurchase.PartName = "SomePart";
                ScenarioDataUpdater.WritePartPurchaseDataToFile(partPurchase);

                await ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));

                Assert.IsFalse(ScenarioStoreSystem.CurrentScenarios["ScenarioUpgradeableFacilities"].GetAllNodes().Any());
                Assert.IsFalse(ScenarioStoreSystem.CurrentScenarios["ScenarioDestructibles"].GetAllNodes().Any());

                var techNodes = ScenarioStoreSystem.CurrentScenarios["ResearchAndDevelopment"]
                    .GetNodes("Tech")
                    .Select(v => v.Value)
                    .ToList();
                Assert.AreEqual(2, techNodes.Count);
                Assert.IsFalse(techNodes[0].GetAllValues().Any(v => v.Key == "part" && v.Value == "SomePart"));
            }
            finally
            {
                await ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));
                ScenarioStoreSystem.CurrentScenarios.Clear();
            }
        }
    }
}
