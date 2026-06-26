using DataDock.Configuration;
using DataDock.Middleware;
using Microsoft.AspNetCore.Http;
using System.Net;
using Xunit;

namespace DataDock.Tests;

/// <summary>
/// Unit tests for <see cref="IpFilterMiddleware"/>.
/// Verifies IPv4, IPv6, CIDR, localhost-always-allowed, and no-filter behaviour.
/// </summary>
public class IpFilterMiddlewareTests
{
    // ── Helpers ───────────────────────────────────────────────────────────────

    private static IpFilterMiddleware CreateMiddleware(string allowedIps)
    {
        var settings = new AppSettings();
        settings.Network.AllowedIps = allowedIps;
        return new IpFilterMiddleware(_ => Task.CompletedTask, settings);
    }

    private static async Task<int> GetStatusCodeAsync(IpFilterMiddleware mw, IPAddress remoteIp)
    {
        var ctx = new DefaultHttpContext();
        ctx.Connection.RemoteIpAddress = remoteIp;
        // Provide a writable response body so WriteAsync succeeds on 403
        ctx.Response.Body = new System.IO.MemoryStream();
        await mw.InvokeAsync(ctx);
        return ctx.Response.StatusCode;
    }

    // ── No filter – everything passes ─────────────────────────────────────────

    [Fact]
    public async Task NoFilter_AllowsAnyIPv4()
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware(""), IPAddress.Parse("1.2.3.4")));

    [Fact]
    public async Task NoFilter_AllowsAnyIPv6()
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware(""), IPAddress.Parse("2001:db8::1")));

    // ── Localhost always allowed ──────────────────────────────────────────────

    [Fact]
    public async Task Localhost_IPv4_AlwaysAllowed_EvenWithRestrictiveFilter()
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("10.0.0.0/8"), IPAddress.Loopback));

    [Fact]
    public async Task Localhost_IPv6_AlwaysAllowed_EvenWithRestrictiveFilter()
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("10.0.0.0/8"), IPAddress.IPv6Loopback));

    [Fact]
    public async Task Localhost_IPv4MappedIPv6_NormalisedAndAllowed()
    {
        // ::ffff:127.0.0.1 should normalise to 127.0.0.1 and be allowed
        var mapped = IPAddress.Loopback.MapToIPv6(); // ::ffff:127.0.0.1
        Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("10.0.0.0/8"), mapped));
    }

    // ── IPv4 exact match ─────────────────────────────────────────────────────

    [Fact]
    public async Task IPv4_ExactMatch_Allowed()
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("192.168.1.10"), IPAddress.Parse("192.168.1.10")));

    [Fact]
    public async Task IPv4_ExactMatch_DifferentAddress_Rejected()
        => Assert.Equal(403, await GetStatusCodeAsync(CreateMiddleware("192.168.1.10"), IPAddress.Parse("192.168.1.11")));

    // ── IPv4 CIDR ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("192.168.1.1")]
    [InlineData("192.168.1.254")]
    public async Task IPv4_Cidr_AddressInRange_Allowed(string ip)
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("192.168.1.0/24"), IPAddress.Parse(ip)));

    [Theory]
    [InlineData("192.168.2.1")]
    [InlineData("10.0.0.1")]
    public async Task IPv4_Cidr_AddressOutOfRange_Rejected(string ip)
        => Assert.Equal(403, await GetStatusCodeAsync(CreateMiddleware("192.168.1.0/24"), IPAddress.Parse(ip)));

    // ── IPv4-mapped IPv6 matches IPv4 rule ────────────────────────────────────

    [Fact]
    public async Task IPv4MappedIPv6_MatchesIPv4CidrRule()
    {
        // ::ffff:192.168.1.5 should normalise to 192.168.1.5 and match the /24 rule
        var mapped = IPAddress.Parse("192.168.1.5").MapToIPv6();
        Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("192.168.1.0/24"), mapped));
    }

    [Fact]
    public async Task IPv4MappedIPv6_NotInRange_Rejected()
    {
        var mapped = IPAddress.Parse("192.168.2.5").MapToIPv6();
        Assert.Equal(403, await GetStatusCodeAsync(CreateMiddleware("192.168.1.0/24"), mapped));
    }

    // ── IPv6 exact match ─────────────────────────────────────────────────────

    [Fact]
    public async Task IPv6_ExactMatch_Allowed()
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("2001:db8::1"), IPAddress.Parse("2001:db8::1")));

    [Fact]
    public async Task IPv6_ExactMatch_DifferentAddress_Rejected()
        => Assert.Equal(403, await GetStatusCodeAsync(CreateMiddleware("2001:db8::1"), IPAddress.Parse("2001:db8::2")));

    // ── IPv6 CIDR ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("2001:db8::1")]
    [InlineData("2001:db8:cafe::1")]
    [InlineData("2001:db8:ffff:ffff:ffff:ffff:ffff:ffff")]
    public async Task IPv6_Cidr_AddressInRange_Allowed(string ip)
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("2001:db8::/32"), IPAddress.Parse(ip)));

    [Theory]
    [InlineData("2001:db9::1")]
    [InlineData("fe80::1")]
    public async Task IPv6_Cidr_AddressOutOfRange_Rejected(string ip)
        => Assert.Equal(403, await GetStatusCodeAsync(CreateMiddleware("2001:db8::/32"), IPAddress.Parse(ip)));

    // ── Mixed IPv4 + IPv6 rules ───────────────────────────────────────────────

    [Theory]
    [InlineData("192.168.1.5")]
    [InlineData("2001:db8::10")]
    public async Task MixedRules_AllowsBothIPv4AndIPv6(string ip)
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("192.168.1.0/24,2001:db8::/32"), IPAddress.Parse(ip)));

    [Fact]
    public async Task MixedRules_RejectsAddressNotInAnyRule()
        => Assert.Equal(403, await GetStatusCodeAsync(CreateMiddleware("192.168.1.0/24,2001:db8::/32"), IPAddress.Parse("10.0.0.1")));

    // ── Invalid / malformed entries are silently skipped ──────────────────────

    [Fact]
    public async Task MalformedEntry_SkippedGracefully_ValidEntryStillWorks()
        => Assert.Equal(200, await GetStatusCodeAsync(CreateMiddleware("not-an-ip, 192.168.1.10"), IPAddress.Parse("192.168.1.10")));
}
