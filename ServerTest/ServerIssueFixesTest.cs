using LmpCommon;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Chat;
using LmpCommon.Message.Data.Scenario;
using LmpCommon.Message.Server;
using LunaConfigNode.CfgNode;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Client;
using Server.Context;
using Server.Settings.Structures;
using Server.System;
using Server.System.Scenario;
using Server.Web.Structures.Settings;
using StbImageSharp;
using StbImageWriteSharp;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ServerTest
{
    [TestClass]
    public class ServerIssueFixesTest
    {
        private string _originalDataDirectory;
        private string _tempDirectory;
        private bool _originalSyncCustomWaypoints;
        private float _originalAutoNuke;

        [TestInitialize]
        public void Setup()
        {
            _originalDataDirectory = ServerContext.DataDirectory;
            _tempDirectory = Path.Combine(Path.GetTempPath(), "LMPIssueFixes_" + Guid.NewGuid().ToString("N"));
            ServerContext.SetDataDirectory(_tempDirectory);
            Directory.CreateDirectory(ServerContext.UniverseDirectory);
            Directory.CreateDirectory(ScenarioSystem.ScenariosPath);
            ScenarioStoreSystem.CurrentScenarios.Clear();

            _originalSyncCustomWaypoints = GeneralSettings.SettingsStore.SyncCustomWaypoints;
            _originalAutoNuke = GeneralSettings.SettingsStore.AutoNuke;
        }

        [TestCleanup]
        public void Cleanup()
        {
            WaitForPendingScenarioUpdates();
            GeneralSettings.SettingsStore.SyncCustomWaypoints = _originalSyncCustomWaypoints;
            GeneralSettings.SettingsStore.AutoNuke = _originalAutoNuke;
            ScenarioStoreSystem.CurrentScenarios.Clear();
            TestCleanupHelper.CloseLunaLogWriter();
            ServerContext.SetDataDirectory(_originalDataDirectory);
            if (Directory.Exists(_tempDirectory))
                Directory.Delete(_tempDirectory, true);
        }

        private static void WaitForPendingScenarioUpdates()
        {
            ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        }

        private static byte[] CreatePng(int width, int height)
        {
            var pixels = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var index = (y * width + x) * 4;
                    pixels[index] = (byte)(x % 256);
                    pixels[index + 1] = (byte)(y % 256);
                    pixels[index + 2] = 128;
                    pixels[index + 3] = 255;
                }
            }

            using (var stream = new MemoryStream())
            {
                var writer = new ImageWriter();
                writer.WritePng(pixels, width, height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, stream);
                return stream.ToArray();
            }
        }

        private static void AssertPngDimensions(byte[] pngData, int expectedWidth, int expectedHeight)
        {
            using (var stream = new MemoryStream(pngData))
            {
                var info = ImageInfo.FromStream(stream);
                Assert.IsTrue(info.HasValue, "Expected a valid PNG image");
                Assert.AreEqual(expectedWidth, info.Value.Width);
                Assert.AreEqual(expectedHeight, info.Value.Height);
            }
        }

        [TestMethod]
        public void TestScreenshotTryReadImageDimensions()
        {
            var largePath = Path.Combine(_tempDirectory, "large.png");
            var smallPath = Path.Combine(_tempDirectory, "small.png");
            File.WriteAllBytes(largePath, CreatePng(400, 200));
            File.WriteAllBytes(smallPath, CreatePng(64, 32));

            Assert.IsTrue(ScreenshotSystem.TryReadImageDimensions(largePath, out var width, out var height));
            Assert.AreEqual((ushort)400, width);
            Assert.AreEqual((ushort)200, height);

            Assert.IsTrue(ScreenshotSystem.TryReadImageDimensions(smallPath, out width, out height));
            Assert.AreEqual((ushort)64, width);
            Assert.AreEqual((ushort)32, height);

            var corruptPath = Path.Combine(_tempDirectory, "corrupt.png");
            File.WriteAllBytes(corruptPath, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
            Assert.IsFalse(ScreenshotSystem.TryReadImageDimensions(corruptPath, out _, out _));
        }

        [TestMethod]
        public void TestScreenshotScaleImageResizesKeepingAspectRatio()
        {
            var png = CreatePng(400, 200);

            var scaled = ScreenshotSystem.ScaleImage(png, png.Length, 100, 100);

            Assert.IsTrue(scaled.Length > 0);
            Assert.AreEqual((byte)0x89, scaled[0]);
            Assert.AreEqual((byte)0x50, scaled[1]);
            AssertPngDimensions(scaled, 100, 50);
        }

        [TestMethod]
        public void TestScreenshotScaleImageReturnsCopyWhenWithinBounds()
        {
            var png = CreatePng(64, 32);
            var original = (byte[])png.Clone();

            var scaled = ScreenshotSystem.ScaleImage(png, png.Length, 100, 100);

            Assert.AreNotSame(png, scaled);
            CollectionAssert.AreEqual(original, png, "Input buffer must not be modified");
            CollectionAssert.AreEqual(original, scaled);

            scaled[0] ^= 0xFF;
            CollectionAssert.AreEqual(original, png, "Returned copy must not alias the input buffer");
        }

        [TestMethod]
        public void TestScreenshotScaleImageThrowsOnCorruptedData()
        {
            var corrupt = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };

            Assert.ThrowsException<InvalidDataException>(() =>
                ScreenshotSystem.ScaleImage(corrupt, corrupt.Length, 100, 100));
        }

        [TestMethod]
        public void TestScreenshotCreateMiniature()
        {
            var largePath = Path.Combine(_tempDirectory, "400x200.png");
            File.WriteAllBytes(largePath, CreatePng(400, 200));
            ScreenshotSystem.CreateMiniature(largePath);

            var largeSmallPath = Path.Combine(_tempDirectory, "small_400x200.png");
            Assert.IsTrue(File.Exists(largeSmallPath), "Miniature for large screenshot should be created");
            Assert.IsTrue(ScreenshotSystem.TryReadImageDimensions(largeSmallPath, out var width, out var height));
            Assert.AreEqual((ushort)120, width);
            Assert.AreEqual((ushort)60, height);

            var smallPath = Path.Combine(_tempDirectory, "64x32.png");
            File.WriteAllBytes(smallPath, CreatePng(64, 32));
            ScreenshotSystem.CreateMiniature(smallPath);

            var smallSmallPath = Path.Combine(_tempDirectory, "small_64x32.png");
            Assert.IsTrue(File.Exists(smallSmallPath), "Miniature for small screenshot should be created");
            Assert.IsTrue(ScreenshotSystem.TryReadImageDimensions(smallSmallPath, out width, out height));
            Assert.AreEqual((ushort)64, width);
            Assert.AreEqual((ushort)32, height);
        }

        [TestMethod]
        public async Task TestClientStructureSendThreadUsesThreadPoolAndStopsQuicklyOnDisconnect()
        {
            var client = new ClientStructure(null) { PlayerName = "TestPlayer" };
            Assert.IsFalse(client.SendThread is Task<Task>, "SendThread must not be a nested Task<Task>");

            client.ConnectionStatus = ConnectionStatus.Disconnected;

            var chatData = ServerContext.ServerMessageFactory.CreateNewMessageData<ChatMsgData>();
            chatData.Text = "hello";
            var message = ServerContext.ServerMessageFactory.CreateNew<ChatSrvMsg>(chatData);

            client.EnqueueMessage(message);
            Assert.IsTrue(client.SendMessageQueue.TryDequeue(out var queued));
            Assert.AreSame(message, queued);

            var completed = await Task.WhenAny(client.SendThread, Task.Delay(TimeSpan.FromSeconds(2)));
            Assert.AreSame(client.SendThread, completed, "Send thread should finish quickly after disconnect");
            Assert.IsTrue(client.SendThread.IsCompleted);
        }

        [TestMethod]
        public async Task TestScenarioCustomWaypointsRespectsSyncSetting()
        {
            var scenarioName = IgnoredScenarios.CustomWaypointsScenarioName;
            var scenarioText = "name = ScenarioCustomWaypoints\nWAYPOINTS\n{\n    name = wp1\n}";
            var scenarioBytes = Encoding.UTF8.GetBytes(scenarioText);

            // Disabled: received custom waypoints are ignored.
            GeneralSettings.SettingsStore.SyncCustomWaypoints = false;
            ScenarioStoreSystem.CurrentScenarios.Clear();
            var incoming = ServerContext.ServerMessageFactory.CreateNewMessageData<ScenarioDataMsgData>();
            incoming.ScenarioCount = 1;
            incoming.ScenariosData = new[]
            {
                new ScenarioInfo
                {
                    Module = scenarioName,
                    Data = scenarioBytes,
                    NumBytes = scenarioBytes.Length
                }
            };
            var receivingClient = new ClientStructure(null)
            {
                PlayerName = "Player1",
                ConnectionStatus = ConnectionStatus.Disconnected
            };
            ScenarioSystem.ParseReceivedScenarioData(receivingClient, incoming);
            await ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));
            Assert.IsFalse(ScenarioStoreSystem.CurrentScenarios.ContainsKey(scenarioName));

            // Disabled: stored custom waypoints are not sent.
            ScenarioStoreSystem.CurrentScenarios[scenarioName] = new ConfigNode(scenarioText) { Name = scenarioName };
            ScenarioStoreSystem.CurrentScenarios["OtherScenario"] = new ConfigNode("value = 1") { Name = "OtherScenario" };
            var sendingClient = new ClientStructure(null)
            {
                PlayerName = "Player1",
                ConnectionStatus = ConnectionStatus.Disconnected
            };
            ScenarioSystem.SendScenarioModules(sendingClient);
            Assert.IsTrue(sendingClient.SendMessageQueue.TryDequeue(out var queuedMessage));
            var sentData = queuedMessage.Data as ScenarioDataMsgData;
            Assert.IsNotNull(sentData);
            Assert.AreEqual(1, sentData.ScenarioCount);
            Assert.AreEqual("OtherScenario", sentData.ScenariosData[0].Module);

            // Enabled: received custom waypoints are persisted.
            GeneralSettings.SettingsStore.SyncCustomWaypoints = true;
            ScenarioStoreSystem.CurrentScenarios.Clear();
            incoming = ServerContext.ServerMessageFactory.CreateNewMessageData<ScenarioDataMsgData>();
            incoming.ScenarioCount = 1;
            incoming.ScenariosData = new[]
            {
                new ScenarioInfo
                {
                    Module = scenarioName,
                    Data = scenarioBytes,
                    NumBytes = scenarioBytes.Length
                }
            };
            ScenarioSystem.ParseReceivedScenarioData(receivingClient, incoming);
            await ScenarioDataUpdater.WaitForPendingUpdatesAsync(TimeSpan.FromSeconds(5));
            Assert.IsTrue(ScenarioStoreSystem.CurrentScenarios.ContainsKey(scenarioName));

            // Enabled: stored custom waypoints are sent.
            var sendingClientEnabled = new ClientStructure(null)
            {
                PlayerName = "Player1",
                ConnectionStatus = ConnectionStatus.Disconnected
            };
            ScenarioSystem.SendScenarioModules(sendingClientEnabled);
            Assert.IsTrue(sendingClientEnabled.SendMessageQueue.TryDequeue(out var queuedMessageEnabled));
            var sentDataEnabled = queuedMessageEnabled.Data as ScenarioDataMsgData;
            Assert.IsNotNull(sentDataEnabled);
            Assert.IsTrue(sentDataEnabled.ScenariosData.Any(s =>
                string.Equals(s.Module, scenarioName, StringComparison.OrdinalIgnoreCase)));
        }

        [TestMethod]
        public void TestServerGeneralSettingsReflectsGeneralSettingsStore()
        {
            GeneralSettings.SettingsStore.AutoNuke = 12.5f;
            GeneralSettings.SettingsStore.SyncCustomWaypoints = false;

            var settings = new ServerGeneralSettings();
            Assert.AreEqual(12.5f, settings.AutoNuke);
            Assert.IsFalse(settings.SyncCustomWaypoints);

            GeneralSettings.SettingsStore.SyncCustomWaypoints = true;
            Assert.IsTrue(new ServerGeneralSettings().SyncCustomWaypoints);
        }
    }
}
