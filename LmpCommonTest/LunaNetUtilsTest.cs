using LmpCommon;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Net;
using System.Net.NetworkInformation;

namespace LmpCommonTest
{
    [TestClass]
    public class LunaNetUtilsTest
    {

        [TestMethod]
        public void TestIsIPv6UniqueLocal()
        {
            Assert.IsTrue(IPAddress.Parse("fd94:75af:e2c6:4b56:0:242:ac11:2").IsIPv6UniqueLocal(), "IPAddress.Parse('fd94:75af:e2c6:4b56:0:242:ac11:2').IsIPv6UniqueLocal() should be true");
            Assert.IsTrue(IPAddress.Parse("fd00::1").IsIPv6UniqueLocal(), "IPAddress.Parse('fd00::1').IsIPv6UniqueLocal() should be true");
            Assert.IsFalse(IPAddress.Parse("2620:fe::fe").IsIPv6UniqueLocal(), "IPAddress.Parse('2620:fe::fe').IsIPv6UniqueLocal() should be false");
            Assert.IsFalse(IPAddress.Parse("fe80::2345:6789").IsIPv6UniqueLocal(), "IPAddress.Parse('fe80::2345:6789').IsIPv6UniqueLocal() should be false");
            Assert.IsFalse(IPAddress.Parse("192.0.2.0").IsIPv6UniqueLocal(), "IPAddress.Parse('192.0.2.0').IsIPv6UniqueLocal() should be false");
        }

        [TestMethod]
        public void TestIsPrivateIPv4()
        {
            Assert.IsTrue(IPAddress.Parse("10.0.0.1").IsPrivateIPv4());
            Assert.IsTrue(IPAddress.Parse("10.255.255.254").IsPrivateIPv4());
            Assert.IsTrue(IPAddress.Parse("172.16.0.1").IsPrivateIPv4());
            Assert.IsTrue(IPAddress.Parse("172.31.255.254").IsPrivateIPv4());
            Assert.IsTrue(IPAddress.Parse("192.168.0.1").IsPrivateIPv4());
            Assert.IsTrue(IPAddress.Parse("192.168.255.254").IsPrivateIPv4());

            Assert.IsFalse(IPAddress.Parse("8.8.8.8").IsPrivateIPv4());
            Assert.IsFalse(IPAddress.Parse("172.15.255.255").IsPrivateIPv4());
            Assert.IsFalse(IPAddress.Parse("172.32.0.1").IsPrivateIPv4());
            Assert.IsFalse(IPAddress.Parse("192.169.0.1").IsPrivateIPv4());
            Assert.IsFalse(IPAddress.Parse("26.1.2.3").IsPrivateIPv4());
            Assert.IsFalse(IPAddress.Parse("169.254.1.1").IsPrivateIPv4());
            Assert.IsFalse(IPAddress.Parse("fd00::1").IsPrivateIPv4());
            Assert.IsFalse(((IPAddress)null).IsPrivateIPv4());
        }

        [TestMethod]
        public void TestSelectBestInternalIPv4Address()
        {
            var physicalPrivate = new LunaNetUtils.Ipv4InterfaceCandidate(IPAddress.Parse("192.168.1.20"), true, false);
            var radminVpn = new LunaNetUtils.Ipv4InterfaceCandidate(IPAddress.Parse("26.1.2.3"), true, true);
            var hyperV = new LunaNetUtils.Ipv4InterfaceCandidate(IPAddress.Parse("172.17.0.1"), true, true);

            Assert.AreEqual(physicalPrivate.Address,
                LunaNetUtils.SelectBestInternalIPv4Address(new[] { radminVpn, hyperV, physicalPrivate }));
            Assert.AreEqual(physicalPrivate.Address,
                LunaNetUtils.SelectBestInternalIPv4Address(new[] { physicalPrivate, radminVpn }));
            Assert.AreEqual(hyperV.Address,
                LunaNetUtils.SelectBestInternalIPv4Address(new[] { radminVpn, hyperV }));

            var vpsPublic = new LunaNetUtils.Ipv4InterfaceCandidate(IPAddress.Parse("203.0.113.10"), true, false);
            Assert.AreEqual(vpsPublic.Address,
                LunaNetUtils.SelectBestInternalIPv4Address(new[] { hyperV, vpsPublic, radminVpn }));

            var loopback = new LunaNetUtils.Ipv4InterfaceCandidate(IPAddress.Loopback, true, false);
            var linkLocal = new LunaNetUtils.Ipv4InterfaceCandidate(IPAddress.Parse("169.254.10.20"), true, false);
            var ipv6 = new LunaNetUtils.Ipv4InterfaceCandidate(IPAddress.Parse("2001:db8::1"), true, false);
            var nullAddress = new LunaNetUtils.Ipv4InterfaceCandidate(null, true, false);
            Assert.AreEqual(IPAddress.Loopback,
                LunaNetUtils.SelectBestInternalIPv4Address(new[] { loopback, linkLocal, ipv6, nullAddress }));
            Assert.AreEqual(IPAddress.Loopback, LunaNetUtils.SelectBestInternalIPv4Address(null));
            Assert.AreEqual(IPAddress.Loopback, LunaNetUtils.SelectBestInternalIPv4Address(new LunaNetUtils.Ipv4InterfaceCandidate[0]));

            var downPrivate = new LunaNetUtils.Ipv4InterfaceCandidate(IPAddress.Parse("10.0.0.5"), false, false);
            Assert.AreEqual(downPrivate.Address,
                LunaNetUtils.SelectBestInternalIPv4Address(new[] { downPrivate, linkLocal }));
        }

        [TestMethod]
        public void TestIsVirtualOrVpnInterface()
        {
            Assert.IsTrue(LunaNetUtils.IsVirtualOrVpnInterface(NetworkInterfaceType.Tunnel, "tunnel", "Any"));
            Assert.IsTrue(LunaNetUtils.IsVirtualOrVpnInterface(NetworkInterfaceType.Ppp, "ppp0", "Any"));
            Assert.IsTrue(LunaNetUtils.IsVirtualOrVpnInterface(NetworkInterfaceType.Ethernet, "Radmin VPN", "Radmin VPN Ethernet Adapter"));
            Assert.IsTrue(LunaNetUtils.IsVirtualOrVpnInterface(NetworkInterfaceType.Ethernet, "Ethernet", "Hyper-V Virtual Ethernet Adapter"));
            Assert.IsTrue(LunaNetUtils.IsVirtualOrVpnInterface(NetworkInterfaceType.Ethernet, "vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter"));
            Assert.IsFalse(LunaNetUtils.IsVirtualOrVpnInterface(NetworkInterfaceType.Ethernet, "Ethernet", "Intel(R) Ethernet Connection"));
            Assert.IsTrue(LunaNetUtils.IsVirtualOrVpnInterface(NetworkInterfaceType.Ethernet, "tun0", "Some Adapter"));
            Assert.IsFalse(LunaNetUtils.IsVirtualOrVpnInterface(NetworkInterfaceType.Ethernet, "Ethernet", "Fortune Teller Network Adapter"));
        }

    }
}
