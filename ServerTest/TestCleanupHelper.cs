using Server.Log;
using System.IO;
using System.Reflection;

namespace ServerTest
{
    internal static class TestCleanupHelper
    {
        /// <summary>
        /// LunaLog keeps a persistent StreamWriter open under ServerContext.DataDirectory.
        /// Close it before tests delete their temporary data directories on Windows.
        /// </summary>
        public static void CloseLunaLogWriter()
        {
            var type = typeof(LunaLog);
            var writeLockField = type.GetField("WriteLock", BindingFlags.NonPublic | BindingFlags.Static);
            var writerField = type.GetField("_writer", BindingFlags.NonPublic | BindingFlags.Static);
            if (writeLockField == null || writerField == null)
                return;

            var writeLock = writeLockField.GetValue(null);
            lock (writeLock)
            {
                if (writerField.GetValue(null) is StreamWriter writer)
                {
                    try
                    {
                        writer.Flush();
                    }
                    catch
                    {
                        // Ignore cleanup failures in tests.
                    }

                    try
                    {
                        writer.Dispose();
                    }
                    catch
                    {
                        // Ignore cleanup failures in tests.
                    }

                    writerField.SetValue(null, null);
                }
            }
        }
    }
}
