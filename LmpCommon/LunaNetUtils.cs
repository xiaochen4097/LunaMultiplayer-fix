using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
#if NET
using System.Net.Http;
#else
#pragma warning disable SYSLIB0014
#endif

namespace LmpCommon
{
    public static class LunaNetUtils
    {
#if NET
        private static readonly HttpClient SharedHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
#endif

        private static readonly string[] VirtualOrVpnKeywords =
        {
            "radmin", "hamachi", "zerotier", "tailscale", "wireguard", "openvpn",
            "wintun", "tap-windows", "nordlynx", "virtualbox", "vmware",
            "hyper-v", "vethernet", "docker", "wsl", "vpn", "utun"
        };

        public static bool IsTcpPortInUse(int port)
        {
            try
            {
                return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port);
            }
            catch (Exception)
            {
                //This fails on macOS High Sierra
                return false;
            }
        }

        public static bool IsUdpPortInUse(int port)
        {
            try
            {
                return IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == port);
            }
            catch (Exception)
            {
                //This fails on macOS High Sierra
                return false;
            }
        }

        public static IPAddress GetOwnInternalIPv4Address()
        {
            try
            {
                var candidates = new List<Ipv4InterfaceCandidate>();
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter == null
                        || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback
                        || adapter.NetworkInterfaceType == NetworkInterfaceType.Unknown)
                        continue;

                    var isUp = adapter.OperationalStatus == OperationalStatus.Up;
                    var isVirtualOrVpn = IsVirtualOrVpnInterface(adapter.NetworkInterfaceType, adapter.Name, adapter.Description);

                    try
                    {
                        var properties = adapter.GetIPProperties();
                        foreach (var unicastAddress in properties.UnicastAddresses)
                        {
                            var address = unicastAddress?.Address;
                            if (address != null && address.AddressFamily == AddressFamily.InterNetwork)
                            {
                                candidates.Add(new Ipv4InterfaceCandidate(address, isUp, isVirtualOrVpn));
                            }
                        }
                    }
                    catch (Exception)
                    {
                        // Skip adapters whose properties cannot be read on this platform
                    }
                }

                return SelectBestInternalIPv4Address(candidates);
            }
            catch (Exception)
            {
                return IPAddress.Loopback;
            }
        }

        /// <summary>
        /// Returns true when the address is an RFC 1918 private IPv4 address.
        /// </summary>
        public static bool IsPrivateIPv4(this IPAddress address)
        {
            if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
                return false;

            var bytes = address.GetAddressBytes();
            if (bytes.Length != 4)
                return false;

            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                || (bytes[0] == 192 && bytes[1] == 168);
        }

        internal static bool IsLinkLocalIPv4(IPAddress address)
        {
            if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
                return false;

            var bytes = address.GetAddressBytes();
            return bytes.Length == 4 && bytes[0] == 169 && bytes[1] == 254;
        }

        internal static bool IsVirtualOrVpnInterface(NetworkInterfaceType type, string name, string description)
        {
            if (type == NetworkInterfaceType.Tunnel || type == NetworkInterfaceType.Ppp)
                return true;

            return IsTunOrTapInterfaceName(name)
                || ContainsVirtualOrVpnKeyword(name)
                || ContainsVirtualOrVpnKeyword(description);
        }

        private static bool IsTunOrTapInterfaceName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;

            if (string.Equals(name, "tun", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "tap", StringComparison.OrdinalIgnoreCase))
                return true;

            if (name.Length >= 4
                && (name.StartsWith("tun", StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith("tap", StringComparison.OrdinalIgnoreCase))
                && char.IsDigit(name[3]))
                return true;

            return false;
        }

        internal static IPAddress SelectBestInternalIPv4Address(IEnumerable<Ipv4InterfaceCandidate> candidates)
        {
            if (candidates == null)
                return IPAddress.Loopback;

            IPAddress bestAddress = null;
            var bestPriority = int.MaxValue;

            foreach (var candidate in candidates)
            {
                var address = candidate.Address;
                if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
                    continue;
                if (IPAddress.IsLoopback(address) || IsLinkLocalIPv4(address))
                    continue;

                var priority = GetCandidatePriority(candidate);
                if (priority < bestPriority)
                {
                    bestPriority = priority;
                    bestAddress = address;
                }
            }

            return bestAddress ?? IPAddress.Loopback;
        }

        public static UnicastIPAddressInformation GetOwnInternalIPv6Network()
        {
            var ni = GetNetworkInterface(AddressFamily.InterNetworkV6);
            if (ni == null)
            {
                return null;
            }

            var properties = ni.GetIPProperties();
            foreach (var unicastAddress in properties.UnicastAddresses)
            {
                if (unicastAddress?.Address != null
                    && unicastAddress.Address.AddressFamily == AddressFamily.InterNetworkV6
                    && !unicastAddress.Address.IsIPv6UniqueLocal() && !unicastAddress.Address.IsIPv6LinkLocal
                    && !unicastAddress.Address.IsIPv6SiteLocal && !unicastAddress.Address.IsIPv6Teredo)
                {
                    return unicastAddress;
                }
            }

            return null;
        }

        public static IPAddress GetOwnInternalIPv6Address()
        {
            var info = GetOwnInternalIPv6Network();
            if (info == null)
                return IPAddress.IPv6Loopback;

            return info.Address;
        }

        /// <summary>
        /// Gets whether the address is an IPv6 Unique Local address.
        /// Backport of https://github.com/dotnet/runtime/pull/48853 landing in .NET 6
        /// </summary>
        public static bool IsIPv6UniqueLocal(this IPAddress address)
        {
            if (address.AddressFamily != AddressFamily.InterNetworkV6)
                return false;
            var bytes = address.GetAddressBytes();
            if (bytes.Length != 16)
                return false;
            return (bytes[0] & 0xFE) == 0xFC;
        }

        public static IPAddress GetOwnExternalIpAddress()
        {
            var currentIpAddress = TryGetIpAddress("https://ip.42.pl/raw");

            if (string.IsNullOrEmpty(currentIpAddress))
                currentIpAddress = TryGetIpAddress("https://api.ipify.org/");
            if (string.IsNullOrEmpty(currentIpAddress))
                currentIpAddress = TryGetIpAddress("https://httpbin.org/ip");
            if (string.IsNullOrEmpty(currentIpAddress))
                currentIpAddress = TryGetIpAddress("http://checkip.dyndns.org");

            return IPAddress.TryParse(currentIpAddress, out var ipAddress) ? ipAddress : null;
        }

        // TODO IPv6: This does not return AAAA records of hostnames.
        // However it is only used to parse the dedicated and master server list,
        // and server<->master and client<->master connections are IPv4-only, so the master
        // server gets the public IPv4 address.
        public static IPEndPoint CreateEndpointFromString(string endpoint)
        {
            try
            {
                    // [2001:db8::1]:8800
                    // 192.0.2.1:8800
                    var indexOfPortSeparator = endpoint.LastIndexOf(":", StringComparison.Ordinal);
                    var ip = endpoint.Substring(0, indexOfPortSeparator);
                    var port = int.Parse(endpoint.Substring(indexOfPortSeparator + 1));
                    if (IPAddress.TryParse(ip, out var addr))
                        return new IPEndPoint(addr, port);

                    var dnsIp = Dns.GetHostAddresses(ip.Trim());
                    var ipv4Address = dnsIp.FirstOrDefault(d => d.AddressFamily == AddressFamily.InterNetwork);
                    return ipv4Address != null ? new IPEndPoint(ipv4Address, port) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static IPAddress[] CreateAddressFromString(string address)
        {
            try
            {
                if (IPAddress.TryParse(address, out var ip))
                {
                    return new []{ ip };
                }
                return Dns.GetHostAddresses(address);
            }
            catch (Exception)
            {
                return new IPAddress[]{};
            }
        }

        #region Private

#if NET
        private static string TryGetIpAddress(string url)
        {
            try
            {
                var content = SharedHttpClient.GetStringAsync(url).GetAwaiter().GetResult();
                var ipRegEx = new Regex(@"\b\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}\b");
                var result = ipRegEx.Matches(content);

                if (result.Count > 0 && IPAddress.TryParse(result[0].Value, out var ip))
                    return ip.ToString();
            }
            catch
            {
                // ignored
            }

            return null;
        }
#else
        private static string TryGetIpAddress(string url)
        {
            try
            {
                using (var client = new WebClient())
                using (var stream = client.OpenRead(url))
                {
                    if (stream == null) return null;
                    using (var reader = new StreamReader(stream))
                    {
                        var ipRegEx = new Regex(@"\b\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}\b");
                        var result = ipRegEx.Matches(reader.ReadToEnd());

                        if (result.Count > 0 && IPAddress.TryParse(result[0].Value, out var ip))
                            return ip.ToString();
                    }
                }
            }
            catch
            {
                // ignored
            }

            return null;
        }
#endif

        private static bool ContainsVirtualOrVpnKeyword(string value)
        {
            if (string.IsNullOrEmpty(value))
                return false;

            for (var i = 0; i < VirtualOrVpnKeywords.Length; i++)
            {
                if (value.IndexOf(VirtualOrVpnKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }

            return false;
        }

        private static int GetCandidatePriority(Ipv4InterfaceCandidate candidate)
        {
            if (candidate.IsUp)
            {
                if (!candidate.IsVirtualOrVpn)
                    return candidate.Address.IsPrivateIPv4() ? 1 : 2;

                return candidate.Address.IsPrivateIPv4() ? 3 : 4;
            }

            return candidate.Address.IsPrivateIPv4() ? 5 : 6;
        }

        private static NetworkInterface GetNetworkInterface(AddressFamily addressFamily)
        {
            try
            {
                var nics = NetworkInterface.GetAllNetworkInterfaces();
                if (nics.Length < 1)
                    return null;

                NetworkInterface best = null;
                NetworkInterface tunnelWithAddress = null;
                NetworkInterface tunnelBest = null;

                foreach (var adapter in nics)
                {
                    if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback || adapter.NetworkInterfaceType == NetworkInterfaceType.Unknown)
                        continue;
                    var ipVersion = addressFamily == AddressFamily.InterNetwork
                        ? NetworkInterfaceComponent.IPv4
                        : NetworkInterfaceComponent.IPv6;
                    if (!adapter.Supports(ipVersion))
                        continue;

                    var isTunnel = addressFamily == AddressFamily.InterNetworkV6
                        && adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel;
                    var isUp = adapter.OperationalStatus == OperationalStatus.Up;
                    var hasAddress = HasAddressOfFamily(adapter, addressFamily);

                    if (isTunnel)
                    {
                        if (tunnelBest == null)
                            tunnelBest = adapter;
                        if (isUp && hasAddress && tunnelWithAddress == null)
                            tunnelWithAddress = adapter;
                        continue;
                    }

                    if (best == null)
                        best = adapter;

                    // Make sure this adapter has an address of the specified family
                    if (isUp && hasAddress)
                        return adapter;
                }

                return tunnelWithAddress ?? best ?? tunnelBest;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool HasAddressOfFamily(NetworkInterface adapter, AddressFamily addressFamily)
        {
            var properties = adapter.GetIPProperties();
            foreach (var unicastAddress in properties.UnicastAddresses)
            {
                if (unicastAddress?.Address != null && unicastAddress.Address.AddressFamily == addressFamily)
                    return true;
            }
            return false;
        }

        internal struct Ipv4InterfaceCandidate
        {
            public Ipv4InterfaceCandidate(IPAddress address, bool isUp, bool isVirtualOrVpn)
            {
                Address = address;
                IsUp = isUp;
                IsVirtualOrVpn = isVirtualOrVpn;
            }

            public IPAddress Address;
            public bool IsUp;
            public bool IsVirtualOrVpn;
        }

        #endregion
    }
}
