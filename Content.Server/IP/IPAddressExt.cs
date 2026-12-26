using System.Diagnostics.CodeAnalysis;
using System.Net;
using NpgsqlTypes;

namespace Content.Server.IP
{
    public static class IPAddressExt
    {
        // Npgsql used to map inet types as a tuple like this.
        // I'm upgrading the dependencies and I don't wanna rewrite a bunch of DB code, so a few helpers it shall be.
        public static NpgsqlInet ToNpgsqlInet(this (IPAddress, int) tuple)
        {
            return new NpgsqlInet(tuple.Item1, (byte)tuple.Item2);
        }

        public static (IPAddress, int) ToTuple(this NpgsqlInet inet)
        {
            return (inet.Address, inet.Netmask);
        }

        // Taken from https://stackoverflow.com/a/56461160/4678631
        public static bool IsInSubnet(this System.Net.IPAddress address, string subnetMask)
        {
            var slashIdx = subnetMask.IndexOf("/", StringComparison.Ordinal);
            if (slashIdx == -1)
            {
                // We only handle netmasks in format "IP/PrefixLength".
                throw new NotSupportedException("Only SubNetMasks with a given prefix length are supported.");
            }

            // First parse the address of the netmask before the prefix length.
            var maskAddress = System.Net.IPAddress.Parse(subnetMask[..slashIdx]);

            return address.IsInSubnet(maskAddress, int.Parse(subnetMask[(slashIdx + 1)..])); // Arcane-Edit: Local family check and prefix parsing > Delegate to common normalized comparison
        }

        public static bool IsInSubnet(this System.Net.IPAddress address, (System.Net.IPAddress maskAddress, int maskLength) tuple)
        {
            return address.IsInSubnet(tuple.maskAddress, tuple.maskLength);
        }

        public static bool IsInSubnet(this System.Net.IPAddress address, System.Net.IPAddress maskAddress, int maskLength)
        {
            // Arcane-Edit-Start: Normalize mapped IPv4 and compare CIDR in network byte order.
            if (address.IsIPv4MappedToIPv6)
                address = address.MapToIPv4();
            if (maskAddress.IsIPv4MappedToIPv6)
            {
                maskAddress = maskAddress.MapToIPv4();
                maskLength -= 96;
            }

            if (maskAddress.AddressFamily != address.AddressFamily)
                return false;

            Span<byte> addressBytes = stackalloc byte[16];
            Span<byte> maskBytes = stackalloc byte[16];
            if (!address.TryWriteBytes(addressBytes, out var length) ||
                !maskAddress.TryWriteBytes(maskBytes, out _) ||
                maskLength < 0 || maskLength > length * 8)
                return false;

            var wholeBytes = maskLength / 8;
            if (!addressBytes[..wholeBytes].SequenceEqual(maskBytes[..wholeBytes]))
                return false;

            var remainingBits = maskLength % 8;
            if (remainingBits == 0)
                return true;

            // A CIDR prefix specifies the most significant bits of a partial byte.
            var mask = 0xff << (8 - remainingBits);
            return (addressBytes[wholeBytes] & mask) == (maskBytes[wholeBytes] & mask);
            // Arcane-Edit-End
        }
    }
}
