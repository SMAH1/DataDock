using DataDock.Configuration;
using System.Net;

namespace DataDock.Middleware;

/// <summary>
/// Middleware that restricts incoming connections to a configurable set of
/// IPv4/IPv6 addresses or CIDR ranges (Network.AllowedIps).
///
/// Rules:
///   • Empty / whitespace          → allow all (default behaviour).
///   • Loopback (127.0.0.1 / ::1)  → always allowed, even when a filter is active.
///   • Single IP (IPv4 or IPv6)    → exact match, e.g. "192.168.1.10" or "2001:db8::1".
///   • CIDR range (IPv4 or IPv6)   → subnet match, e.g. "192.168.1.0/24" or "2001:db8::/32".
///   • Multiple entries            → comma-separated.
///   • IPv4-mapped IPv6 (::ffff:x.x.x.x) is normalised to IPv4 before matching.
///
/// Rejected requests receive HTTP 403 with a plain-text body.
/// </summary>
public sealed class IpFilterMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IReadOnlyList<IpRule> _rules;

    public IpFilterMiddleware(RequestDelegate next, AppSettings settings)
    {
        _next = next;
        _rules = ParseRules(settings.Network.AllowedIps);
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        if (_rules.Count > 0)
        {
            var remoteIp = ctx.Connection.RemoteIpAddress;
            if (remoteIp is null || !IsAllowed(remoteIp))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                ctx.Response.ContentType = "text/plain";
                await ctx.Response.WriteAsync("Forbidden: your IP address is not allowed.");
                return;
            }
        }

        await _next(ctx);
    }

    // ── Matching ──────────────────────────────────────────────────────────────

    private bool IsAllowed(IPAddress remote)
    {
        // Normalise IPv4-mapped IPv6 (::ffff:x.x.x.x) to plain IPv4
        if (remote.IsIPv4MappedToIPv6)
            remote = remote.MapToIPv4();

        // Loopback addresses are always allowed
        if (remote.Equals(IPAddress.Loopback) || remote.Equals(IPAddress.IPv6Loopback))
            return true;

        foreach (var rule in _rules)
        {
            if (rule.Matches(remote)) return true;
        }
        return false;
    }

    // ── Rule parsing ──────────────────────────────────────────────────────────

    private static IReadOnlyList<IpRule> ParseRules(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return Array.Empty<IpRule>();

        var rules = new List<IpRule>();
        foreach (var token in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IpRule.TryParse(token, out var rule))
                rules.Add(rule!);
            else
                Console.WriteLine($"[WARN] IpFilter: could not parse entry '{token}' – skipping.");
        }
        return rules;
    }

    // ── Rule types ────────────────────────────────────────────────────────────

    private abstract class IpRule
    {
        public abstract bool Matches(IPAddress ip);

        public static bool TryParse(string token, out IpRule? rule)
        {
            rule = null;

            // CIDR notation: address/prefix (IPv4 or IPv6)
            var slashIdx = token.IndexOf('/');
            if (slashIdx >= 0)
            {
                var networkStr = token[..slashIdx];
                var prefixStr = token[(slashIdx + 1)..];

                if (IPAddress.TryParse(networkStr, out var network)
                    && (network.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ||
                        network.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6)
                    && int.TryParse(prefixStr, out var prefix))
                {
                    int maxPrefix = network.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
                    if (prefix >= 0 && prefix <= maxPrefix)
                    {
                        rule = new CidrRule(network, prefix);
                        return true;
                    }
                }
                return false;
            }

            // Single IP (IPv4 or IPv6)
            if (IPAddress.TryParse(token, out var single)
                && (single.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ||
                    single.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6))
            {
                rule = new SingleIpRule(single);
                return true;
            }

            return false;
        }
    }

    private sealed class SingleIpRule(IPAddress addr) : IpRule
    {
        public override bool Matches(IPAddress ip) => addr.Equals(ip);
    }

    private sealed class CidrRule : IpRule
    {
        private readonly byte[] _networkBytes;
        private readonly byte[] _maskBytes;

        public CidrRule(IPAddress network, int prefix)
        {
            if (network.IsIPv4MappedToIPv6)
                network = network.MapToIPv4();

            _networkBytes = network.GetAddressBytes();
            _maskBytes = BuildMask(_networkBytes.Length, prefix);
        }

        public override bool Matches(IPAddress ip)
        {
            var ipBytes = ip.GetAddressBytes();
            if (ipBytes.Length != _networkBytes.Length) return false;

            for (int i = 0; i < ipBytes.Length; i++)
            {
                if ((ipBytes[i] & _maskBytes[i]) != (_networkBytes[i] & _maskBytes[i]))
                    return false;
            }
            return true;
        }

        private static byte[] BuildMask(int byteLen, int prefix)
        {
            var mask = new byte[byteLen];
            int bits = Math.Clamp(prefix, 0, byteLen * 8);

            for (int i = 0; i < byteLen; i++)
            {
                if (bits >= 8) { mask[i] = 0xFF; bits -= 8; }
                else if (bits > 0) { mask[i] = (byte)(0xFF << (8 - bits)); bits = 0; }
                else { mask[i] = 0x00; }
            }
            return mask;
        }
    }
}
