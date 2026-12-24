using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Settings;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Server;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace LmpCommonTest
{
    [TestClass]
    public class ModAdaptationSerializationTests
    {
        private static readonly ServerMessageFactory ServerFactory = new ServerMessageFactory();
        private static readonly ClientMessageFactory ClientFactory = new ClientMessageFactory();
        private static readonly NetClient Peer = new NetClient(new NetPeerConfiguration("MOD_TESTS"));

        private static TMsg RoundTripClientToServer<TMsg>(TMsg msg) where TMsg : LmpCommon.Message.Interface.IMessageBase
        {
            var expectedSize = msg.GetMessageSize();
            var outgoing = Peer.CreateMessage(expectedSize);
            msg.Serialize(outgoing);
            var realSize = outgoing.LengthBytes;
            Assert.IsTrue(expectedSize >= realSize, $"Expected size {expectedSize} < actual serialized size {realSize}");

            var data = outgoing.ReadBytes(realSize);
            var incoming = Peer.CreateIncomingMessage(NetIncomingMessageType.Data, data);
            incoming.LengthBytes = realSize;
            msg.Recycle();

            return (TMsg)ClientFactory.Deserialize(incoming, Environment.TickCount);
        }

        private static TMsg RoundTripServerToClient<TMsg>(TMsg msg) where TMsg : LmpCommon.Message.Interface.IMessageBase
        {
            var expectedSize = msg.GetMessageSize();
            var outgoing = Peer.CreateMessage(expectedSize);
            msg.Serialize(outgoing);
            var realSize = outgoing.LengthBytes;
            Assert.IsTrue(expectedSize >= realSize, $"Expected size {expectedSize} < actual serialized size {realSize}");

            var data = outgoing.ReadBytes(realSize);
            var incoming = Peer.CreateIncomingMessage(NetIncomingMessageType.Data, data);
            incoming.LengthBytes = realSize;
            msg.Recycle();

            return (TMsg)ServerFactory.Deserialize(incoming, Environment.TickCount);
        }

        [TestMethod]
        public void TestVesselPartSyncFieldMsgRoundTripAllTypesAndModuleIndex()
        {
            var types = new[]
            {
                PartSyncFieldType.Boolean,
                PartSyncFieldType.Short,
                PartSyncFieldType.UShort,
                PartSyncFieldType.Integer,
                PartSyncFieldType.UInteger,
                PartSyncFieldType.Float,
                PartSyncFieldType.Long,
                PartSyncFieldType.ULong,
                PartSyncFieldType.Double,
                PartSyncFieldType.Vector2,
                PartSyncFieldType.Vector3,
                PartSyncFieldType.Quaternion,
                PartSyncFieldType.String,
                PartSyncFieldType.Object,
                PartSyncFieldType.Enum
            };

            foreach (var fieldType in types)
            {
                var msgData = ClientFactory.CreateNewMessageData<VesselPartSyncFieldMsgData>();
                msgData.GameTime = 12345.67;
                msgData.VesselId = Guid.NewGuid();
                msgData.PartFlightId = 987654u;
                msgData.ModuleName = "ModuleB9PartSwitch";
                msgData.ModuleIndex = 3;
                msgData.FieldName = "testField";
                msgData.FieldType = fieldType;
                msgData.BoolValue = true;
                msgData.ShortValue = -123;
                msgData.UShortValue = 54321;
                msgData.IntValue = -99999;
                msgData.UIntValue = 4000000000u;
                msgData.FloatValue = 1.5f;
                msgData.LongValue = -9876543210123L;
                msgData.ULongValue = 12345678901234567UL;
                msgData.DoubleValue = 3.1415926535;
                msgData.VectorValue = new[] { 1f, 2f, 3f };
                msgData.QuaternionValue = new[] { 0.1f, 0.2f, 0.3f, 0.9f };
                msgData.StrValue = fieldType == PartSyncFieldType.Object ? null : "SubtypeAlpha";

                var deserialized = RoundTripClientToServer(ClientFactory.CreateNew<VesselCliMsg>(msgData));
                var result = (VesselPartSyncFieldMsgData)deserialized.Data;

                Assert.AreEqual(987654u, result.PartFlightId);
                Assert.AreEqual("ModuleB9PartSwitch", result.ModuleName);
                Assert.AreEqual((ushort)3, result.ModuleIndex);
                Assert.AreEqual("testField", result.FieldName);
                Assert.AreEqual(fieldType, result.FieldType);

                switch (fieldType)
                {
                    case PartSyncFieldType.Boolean:
                        Assert.IsTrue(result.BoolValue);
                        break;
                    case PartSyncFieldType.Short:
                        Assert.AreEqual((short)-123, result.ShortValue);
                        break;
                    case PartSyncFieldType.UShort:
                        Assert.AreEqual((ushort)54321, result.UShortValue);
                        break;
                    case PartSyncFieldType.Integer:
                        Assert.AreEqual(-99999, result.IntValue);
                        break;
                    case PartSyncFieldType.UInteger:
                        Assert.AreEqual(4000000000u, result.UIntValue);
                        break;
                    case PartSyncFieldType.Float:
                        Assert.AreEqual(1.5f, result.FloatValue);
                        break;
                    case PartSyncFieldType.Long:
                        Assert.AreEqual(-9876543210123L, result.LongValue);
                        break;
                    case PartSyncFieldType.ULong:
                        Assert.AreEqual(12345678901234567UL, result.ULongValue);
                        break;
                    case PartSyncFieldType.Double:
                        Assert.AreEqual(3.1415926535, result.DoubleValue);
                        break;
                    case PartSyncFieldType.Vector2:
                        Assert.AreEqual(1f, result.VectorValue[0]);
                        Assert.AreEqual(2f, result.VectorValue[1]);
                        break;
                    case PartSyncFieldType.Vector3:
                        Assert.AreEqual(1f, result.VectorValue[0]);
                        Assert.AreEqual(2f, result.VectorValue[1]);
                        Assert.AreEqual(3f, result.VectorValue[2]);
                        break;
                    case PartSyncFieldType.Quaternion:
                        Assert.AreEqual(0.1f, result.QuaternionValue[0]);
                        Assert.AreEqual(0.9f, result.QuaternionValue[3]);
                        break;
                    case PartSyncFieldType.String:
                        Assert.AreEqual("SubtypeAlpha", result.StrValue);
                        break;
                    case PartSyncFieldType.Object:
                        Assert.AreEqual(string.Empty, result.StrValue);
                        break;
                    case PartSyncFieldType.Enum:
                        Assert.AreEqual(-99999, result.IntValue);
                        Assert.AreEqual("SubtypeAlpha", result.StrValue);
                        break;
                }

                deserialized.Recycle();
            }
        }

        [TestMethod]
        public void TestVesselPartSyncUiFieldMsgRoundTripStringAndModuleIndex()
        {
            var uiCases = new[]
            {
                PartSyncFieldType.Boolean,
                PartSyncFieldType.Integer,
                PartSyncFieldType.Float,
                PartSyncFieldType.String
            };

            foreach (var fieldType in uiCases)
            {
                var msgData = ClientFactory.CreateNewMessageData<VesselPartSyncUiFieldMsgData>();
                msgData.GameTime = 42.5;
                msgData.VesselId = Guid.NewGuid();
                msgData.PartFlightId = 12345u;
                msgData.ModuleName = "ModuleB9PartSwitch";
                msgData.ModuleIndex = 2;
                msgData.FieldName = "currentSubtype";
                msgData.FieldType = fieldType;
                msgData.BoolValue = true;
                msgData.IntValue = 7;
                msgData.FloatValue = 65.5f;
                msgData.StrValue = "LH2O";

                var deserialized = RoundTripClientToServer(ClientFactory.CreateNew<VesselCliMsg>(msgData));
                var result = (VesselPartSyncUiFieldMsgData)deserialized.Data;

                Assert.AreEqual("ModuleB9PartSwitch", result.ModuleName);
                Assert.AreEqual((ushort)2, result.ModuleIndex);
                Assert.AreEqual("currentSubtype", result.FieldName);
                Assert.AreEqual(fieldType, result.FieldType);

                switch (fieldType)
                {
                    case PartSyncFieldType.Boolean:
                        Assert.IsTrue(result.BoolValue);
                        break;
                    case PartSyncFieldType.Integer:
                        Assert.AreEqual(7, result.IntValue);
                        break;
                    case PartSyncFieldType.Float:
                        Assert.AreEqual(65.5f, result.FloatValue);
                        break;
                    case PartSyncFieldType.String:
                        Assert.AreEqual("LH2O", result.StrValue);
                        break;
                }

                deserialized.Recycle();
            }
        }

        [TestMethod]
        public void TestVesselPartSyncCallMsgRoundTripWithModuleIndex()
        {
            var msgData = ClientFactory.CreateNewMessageData<VesselPartSyncCallMsgData>();
            msgData.GameTime = 99.1;
            msgData.VesselId = Guid.NewGuid();
            msgData.PartFlightId = 777u;
            msgData.ModuleName = "ProceduralFairingDecoupler";
            msgData.ModuleIndex = 4;
            msgData.MethodName = "Jettison";

            var deserialized = RoundTripClientToServer(ClientFactory.CreateNew<VesselCliMsg>(msgData));
            var result = (VesselPartSyncCallMsgData)deserialized.Data;

            Assert.AreEqual(777u, result.PartFlightId);
            Assert.AreEqual("ProceduralFairingDecoupler", result.ModuleName);
            Assert.AreEqual((ushort)4, result.ModuleIndex);
            Assert.AreEqual("Jettison", result.MethodName);

            deserialized.Recycle();
        }

        [TestMethod]
        public void TestSettingsReplyMsgRoundTripIgnoredScenarios()
        {
            var cases = new[]
            {
                null,
                new string[0],
                new[] { "LastKSC", "ToolbarController", "CustomModScenario" }
            };

            foreach (var ignored in cases)
            {
                var msgData = ServerFactory.CreateNewMessageData<SettingsReplyMsgData>();
                msgData.ConsoleIdentifier = "RSS-Server";
                msgData.SyncCustomWaypoints = true;
                msgData.IgnoredScenarios = ignored;

                var deserialized = RoundTripServerToClient(ServerFactory.CreateNew<SetingsSrvMsg>(msgData));
                var result = (SettingsReplyMsgData)deserialized.Data;

                Assert.AreEqual("RSS-Server", result.ConsoleIdentifier);
                Assert.IsTrue(result.SyncCustomWaypoints);
                Assert.IsNotNull(result.IgnoredScenarios);

                var expected = ignored ?? new string[0];
                CollectionAssert.AreEqual(expected, result.IgnoredScenarios);

                deserialized.Recycle();
            }
        }
    }
}
