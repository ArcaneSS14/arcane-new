// SPDX-FileCopyrightText: 2020 Pieter-Jan Briers <pieterjan.briers+git@gmail.com>
// SPDX-FileCopyrightText: 2021 DrSmugleaf <DrSmugleaf@users.noreply.github.com>
// SPDX-FileCopyrightText: 2022 mirrorcult <lunarautomaton6@gmail.com>
// SPDX-FileCopyrightText: 2024 TGRCDev <tgrc@tgrc.dev>
// SPDX-FileCopyrightText: 2025 Aiden <28298836+Aidenkrz@users.noreply.github.com>
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Net;
using Content.Server.IP;
using NUnit.Framework;

namespace Content.Tests.Server.Utility
{
    public sealed class IPAddressExtTest
    {
        [Test]
        [TestCase("192.168.5.85/24", "192.168.5.1")]
        [TestCase("192.168.5.85/24", "192.168.5.254")]
        [TestCase("10.128.240.50/30", "10.128.240.48")]
        [TestCase("10.128.240.50/30", "10.128.240.49")]
        [TestCase("10.128.240.50/30", "10.128.240.50")]
        [TestCase("10.128.240.50/30", "10.128.240.51")]
        // Arcane-Start
        [TestCase("198.51.100.10/0", "10.0.0.1")]
        [TestCase("192.0.2.1/32", "192.0.2.1")]
        [TestCase("192.0.2.0/23", "192.0.3.1")]
        [TestCase("192.0.2.0/24", "::ffff:192.0.2.42")]
        // Arcane-End
        public void IpV4SubnetMaskMatchesValidIpAddress(string netMask, string ipAddress)
        {
            var ipAddressObj = IPAddress.Parse(ipAddress);
            Assert.That(ipAddressObj.IsInSubnet(netMask), Is.True);
        }

        [Test]
        [TestCase("192.168.5.85/24", "192.168.4.254")]
        [TestCase("192.168.5.85/24", "191.168.5.254")]
        [TestCase("10.128.240.50/30", "10.128.240.47")]
        [TestCase("10.128.240.50/30", "10.128.240.52")]
        [TestCase("10.128.240.50/30", "10.128.239.50")]
        [TestCase("10.128.240.50/30", "10.127.240.51")]
        [TestCase("10.128.240.50/30", "2001:0DB8:ABCD:0012:0000:0000:0000:0000")]
        // Arcane-Start
        [TestCase("192.0.2.2/32", "192.0.2.1")]
        [TestCase("192.0.2.2/32", "::ffff:192.0.2.1")]
        [TestCase("192.0.2.0/23", "192.0.4.1")]
        [TestCase("192.0.2.1/-1", "192.0.2.1")]
        [TestCase("192.0.2.1/33", "192.0.2.1")]
        // Arcane-End
        public void IpV4SubnetMaskDoesNotMatchInvalidIpAddress(string netMask, string ipAddress)
        {
            var ipAddressObj = IPAddress.Parse(ipAddress);
            Assert.That(ipAddressObj.IsInSubnet(netMask), Is.False);
        }

        // ReSharper disable StringLiteralTypo
        [Test]
        [TestCase("2001:db8:abcd:0012::0/64", "2001:0DB8:ABCD:0012:0000:0000:0000:0000")]
        [TestCase("2001:db8:abcd:0012::0/64", "2001:0DB8:ABCD:0012:FFFF:FFFF:FFFF:FFFF")]
        [TestCase("2001:db8:abcd:0012::0/64", "2001:0DB8:ABCD:0012:0001:0000:0000:0000")]
        [TestCase("2001:db8:abcd:0012::0/64", "2001:0DB8:ABCD:0012:FFFF:FFFF:FFFF:FFF0")]
        [TestCase("2001:db8:abcd:0012::0/128", "2001:0DB8:ABCD:0012:0000:0000:0000:0000")]
        // Arcane-Start
        [TestCase("2001:db8::2/0", "fd00::1")]
        [TestCase("::ffff:192.0.2.0/120", "192.0.2.1")]
        [TestCase("::ffff:192.0.2.1/128", "::ffff:192.0.2.1")]
        // Arcane-End
        public void IpV6SubnetMaskMatchesValidIpAddress(string netMask, string ipAddress)
        {
            var ipAddressObj = IPAddress.Parse(ipAddress);
            Assert.That(ipAddressObj.IsInSubnet(netMask), Is.True);
        }

        [Test]
        [TestCase("2001:db8:abcd:0012::0/64", "2001:0DB8:ABCD:0011:FFFF:FFFF:FFFF:FFFF")]
        [TestCase("2001:db8:abcd:0012::0/64", "2001:0DB8:ABCD:0013:0000:0000:0000:0000")]
        [TestCase("2001:db8:abcd:0012::0/64", "2001:0DB8:ABCD:0013:0001:0000:0000:0000")]
        [TestCase("2001:db8:abcd:0012::0/64", "2001:0DB8:ABCD:0011:FFFF:FFFF:FFFF:FFF0")]
        [TestCase("2001:db8:abcd:0012::0/128", "2001:0DB8:ABCD:0012:0000:0000:0000:0001")]
        [TestCase("2001:db8:abcd:0012::0/128", "10.128.239.50")]
        // Arcane-Start
        [TestCase("2001:db8::1/129", "2001:db8::1")]
        [TestCase("::ffff:192.0.2.0/95", "192.0.2.1")]
        [TestCase("2001:db8::/0", "192.0.2.1")]
        // Arcane-End
        // ReSharper restore StringLiteralTypo
        public void IpV6SubnetMaskDoesNotMatchInvalidIpAddress(string netMask, string ipAddress)
        {
            var ipAddressObj = IPAddress.Parse(ipAddress);
            Assert.That(ipAddressObj.IsInSubnet(netMask), Is.False);
        }
    }
}
