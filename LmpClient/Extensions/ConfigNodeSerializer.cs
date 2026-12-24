using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LmpClient.Extensions
{
    public static class ConfigNodeSerializer
    {
        static ConfigNodeSerializer()
        {
            //Create the delegates
            var configNodeType = typeof(ConfigNode);

            var writeNodeMethodInfo = configNodeType.GetMethod("WriteNode", BindingFlags.NonPublic | BindingFlags.Instance);
            if (writeNodeMethodInfo == null) return;

            //pass null for instance so we only do the slower reflection part once ever, then provide the instance at runtime
            WriteNodeThunk = (WriteNodeDelegate)Delegate.CreateDelegate(typeof(WriteNodeDelegate), null, writeNodeMethodInfo);

            //these ones really are static and won't have a instance first parameter 
            var preFormatConfigMethodInfo = configNodeType.GetMethod("PreFormatConfig", BindingFlags.NonPublic | BindingFlags.Static);
            if (preFormatConfigMethodInfo == null) return;

            PreFormatConfigThunk = (PreFormatConfigDelegate)Delegate.CreateDelegate(typeof(PreFormatConfigDelegate), null, preFormatConfigMethodInfo);

            var recurseFormatMethodInfo = configNodeType.GetMethod("RecurseFormat",
                BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(List<string[]>) }, null);
            if (recurseFormatMethodInfo == null) return;

            RecurseFormatThunk = (RecurseFormatDelegate)Delegate.CreateDelegate(typeof(RecurseFormatDelegate), null, recurseFormatMethodInfo);
        }

        private static WriteNodeDelegate WriteNodeThunk { get; }
        private static PreFormatConfigDelegate PreFormatConfigThunk { get; }
        private static RecurseFormatDelegate RecurseFormatThunk { get; }

        public static byte[] Serialize(this ConfigNode node)
        {
            if (node == null) throw new ArgumentNullException(nameof(node));

            //Call the insides of what ConfigNode would have called if we said Save(filename)
            using (var stream = new MemoryStream())
            using (var writer = new StreamWriter(stream))
            {
                //we late bind to the instance by passing the instance as the first argument
                WriteNodeThunk(node, writer);
                return stream.ToArray();
            }
        }

        /// <summary>
        /// Use this method to serialize to a given array and avoid generating garbage (if you pool the array given as parameter)
        /// </summary>
        public static void SerializeToArray(this ConfigNode node, byte[] data, out int numBytes)
        {
            try
            {
                if (node == null) throw new ArgumentNullException(nameof(node));
                if (data == null) throw new ArgumentNullException(nameof(data));

                //Call the insides of what ConfigNode would have called if we said Save(filename)
                using (var stream = new MemoryStream(data, 0, data.Length, true))
                using (var writer = new StreamWriter(stream))
                {
                    //we late bind to the instance by passing the instance as the first argument
                    WriteNodeThunk(node, writer);
                    writer.Flush();
                    numBytes = (int)stream.Position;
                }
            }
            catch (Exception e)
            {
                LunaLog.LogError($"Error serializing vessel! Details {e}");
                numBytes = 0;
            }
        }

        /// <summary>
        /// Serializes to a reusable buffer, automatically growing the buffer if a large modded vessel exceeds its capacity.
        /// </summary>
        public static void SerializeToBuffer(this ConfigNode node, ref byte[] data, out int numBytes)
        {
            if (node == null)
            {
                numBytes = 0;
                return;
            }

            if (data != null && data.Length > 0)
            {
                try
                {
                    using (var stream = new MemoryStream(data, 0, data.Length, true))
                    using (var writer = new StreamWriter(stream))
                    {
                        WriteNodeThunk(node, writer);
                        writer.Flush();
                        numBytes = (int)stream.Position;
                        return;
                    }
                }
                catch (NotSupportedException)
                {
                    // Fixed-size buffer overflowed (e.g. large RSS/RO/B9HX/StationParts vessel > 10MB).
                    // Fall through to expandable serialization and resize the pooled buffer.
                }
                catch (Exception e)
                {
                    LunaLog.LogError($"Error serializing vessel! Details {e}");
                    numBytes = 0;
                    return;
                }
            }

            try
            {
                var serialized = node.Serialize();
                numBytes = serialized.Length;
                if (data == null || data.Length < numBytes)
                {
                    var newSize = Math.Max(numBytes, (data?.Length ?? 0) * 2);
                    data = new byte[newSize];
                    LunaLog.Log($"[LMP]: Expanded vessel serialization buffer to {newSize / (1024 * 1024.0):F1} MB for large vessel ({numBytes} bytes).");
                }
                Buffer.BlockCopy(serialized, 0, data, 0, numBytes);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"Error serializing large vessel! Details {e}");
                numBytes = 0;
            }
        }

        public static ConfigNode DeserializeToConfigNode(this byte[] data, int numBytes)
        {
            if (data == null || numBytes <= 0 || numBytes > data.Length || !HasNonZeroByte(data, numBytes))
                return null;

            using (var stream = new MemoryStream(data, 0, numBytes))
            using (var reader = new StreamReader(stream))
            {
                var lines = new List<string>();

                while (!reader.EndOfStream)
                    lines.Add(reader.ReadLine());

                var cfg = PreFormatConfigThunk(lines.ToArray());
                var node = RecurseFormatThunk(cfg);

                return node;
            }
        }

        private static bool HasNonZeroByte(byte[] data, int count)
        {
            for (var i = 0; i < count; i++)
            {
                if (data[i] != 0)
                    return true;
            }
            return false;
        }

        private delegate void WriteNodeDelegate(ConfigNode configNode, StreamWriter writer);

        private delegate List<string[]> PreFormatConfigDelegate(string[] cfgData);

        private delegate ConfigNode RecurseFormatDelegate(List<string[]> cfg);
    }
}