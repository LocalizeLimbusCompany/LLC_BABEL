using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;

namespace LLC_BABEL.Models
{
    public sealed class Ipv4CidrMatcher
    {
        private readonly List<CidrRange> _ranges;

        public Ipv4CidrMatcher(IEnumerable<string> cidrs)
        {
            _ranges = new List<CidrRange>();
            foreach (string cidr in cidrs)
            {
                if (TryParse(cidr, out CidrRange range))
                    _ranges.Add(range);
            }
        }

        public string? FindCidr(string ip)
        {
            if (!TryParseIpv4(ip, out uint value))
                return null;

            foreach (CidrRange range in _ranges)
            {
                if ((value & range.Mask) == range.Network)
                    return range.Cidr;
            }

            return null;
        }

        private static bool TryParse(string cidr, out CidrRange range)
        {
            range = default;
            string[] parts = cidr.Split('/');
            if (parts.Length != 2)
                return false;
            if (!TryParseIpv4(parts[0], out uint network))
                return false;
            if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int prefixLength))
                return false;
            if (prefixLength is < 0 or > 32)
                return false;

            uint mask = prefixLength == 0 ? 0u : uint.MaxValue << (32 - prefixLength);
            range = new CidrRange(cidr, network & mask, mask);
            return true;
        }

        private static bool TryParseIpv4(string ip, out uint value)
        {
            value = 0;
            if (!IPAddress.TryParse(ip, out IPAddress? address))
                return false;

            byte[] bytes = address.GetAddressBytes();
            if (bytes.Length != 4)
                return false;

            value = ((uint)bytes[0] << 24)
                | ((uint)bytes[1] << 16)
                | ((uint)bytes[2] << 8)
                | bytes[3];
            return true;
        }

        private readonly record struct CidrRange(string Cidr, uint Network, uint Mask);
    }
}
