using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace LmpCommon.Time
{
    public static class TimeRetrieverNtp
    {
        private const int DaysTo1900 = 1900 * 365 + 95; // 95 = offset for leap-years etc.
        private const long TicksTo1900 = DaysTo1900 * TimeSpan.TicksPerDay;

        private const byte NtpDataLength = 48;

        public static DateTime GetNtpTime(string server)
        {
            var ntpData = CreateNtpRequestBuffer();

            var addressList = Dns.GetHostEntry(server).AddressList;
            if (addressList == null || addressList.Length == 0)
                throw new InvalidOperationException($"Could not resolve NTP server '{server}'.");

            var serverAddress = new IPEndPoint(addressList[0], 123);

            // ReSharper disable once RedundantAssignment
            var pingDuration = Stopwatch.GetTimestamp(); // temp access (JIT-Compiler need some time at first call)

            using (var socket = new UdpClient(serverAddress.AddressFamily))
            {
                socket.Connect(serverAddress);
                socket.Client.ReceiveTimeout = 5000;
                socket.Send(ntpData, ntpData.Length);

                pingDuration = Stopwatch.GetTimestamp(); // after Send-Method to reduce WinSocket API-Call time
                ntpData = socket.Receive(ref serverAddress);
                pingDuration = Stopwatch.GetTimestamp() - pingDuration;
            }

            if (ntpData == null || ntpData.Length < NtpDataLength)
                throw new InvalidOperationException("Received NTP response is too short.");

            var pingTicks = pingDuration * TimeSpan.TicksPerSecond / Stopwatch.Frequency;

            // optional: display response-time
            // Console.WriteLine("{0:N2} ms", new TimeSpan(pingTicks).TotalMilliseconds);

            var intPart = (long)ntpData[40] << 24 | (long)ntpData[41] << 16 | (long)ntpData[42] << 8 | ntpData[43];
            var fractPart = (long)ntpData[44] << 24 | (long)ntpData[45] << 16 | (long)ntpData[46] << 8 | ntpData[47];
            var netTicks = intPart * TimeSpan.TicksPerSecond + (fractPart * TimeSpan.TicksPerSecond >> 32);

            var networkDateTime = new DateTime(TicksTo1900 + netTicks + pingTicks / 2);

            return networkDateTime;
        }

        private static byte[] CreateNtpRequestBuffer()
        {
            var ntpData = new byte[NtpDataLength];
            ntpData[0] = 0x1B; // LeapIndicator = 0 (no warning), VersionNum = 3 (IPv4 only), Mode = 3 (Client Mode)
            for (var i = 1; i < 48; i++) ntpData[i] = 0;
            return ntpData;
        }
    }
}
