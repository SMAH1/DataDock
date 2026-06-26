using DataDock.Configuration;
using DataDock.Services;
using Xunit;

namespace DataDock.Tests;

/// <summary>
/// Unit tests for <see cref="AccessControl"/> – verifies all security-mode
/// combinations for upload, view, download, delete, and toggle-public operations.
/// </summary>
public class AccessControlTests
{
    // ── NoAuth mode ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoAuth_CanUpload_Always(bool isAuthenticated)
        => Assert.True(AccessControl.CanUpload(SecurityMode.NoAuth, isAuthenticated));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoAuth_CanViewAll_Always(bool isAuthenticated)
        => Assert.True(AccessControl.CanViewAll(SecurityMode.NoAuth, isAuthenticated));

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void NoAuth_CanDownload_Always(bool isAuthenticated, bool itemIsPublic)
        => Assert.True(AccessControl.CanDownload(SecurityMode.NoAuth, isAuthenticated, itemIsPublic));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoAuth_CanDelete_Always(bool isAuthenticated)
        => Assert.True(AccessControl.CanDelete(SecurityMode.NoAuth, isAuthenticated));

    // ── Auth mode ─────────────────────────────────────────────────────────────

    [Fact]
    public void Auth_CanUpload_OnlyWhenAuthenticated()
    {
        Assert.True(AccessControl.CanUpload(SecurityMode.Auth, true));
        Assert.False(AccessControl.CanUpload(SecurityMode.Auth, false));
    }

    [Fact]
    public void Auth_CanViewAll_OnlyWhenAuthenticated()
    {
        Assert.True(AccessControl.CanViewAll(SecurityMode.Auth, true));
        Assert.False(AccessControl.CanViewAll(SecurityMode.Auth, false));
    }

    [Fact]
    public void Auth_CanDownload_PublicItem_WithoutAuth()
    {
        // Anonymous can download public items via direct link
        Assert.True(AccessControl.CanDownload(SecurityMode.Auth, false, itemIsPublic: true));
    }

    [Fact]
    public void Auth_CannotDownload_PrivateItem_WithoutAuth()
    {
        Assert.False(AccessControl.CanDownload(SecurityMode.Auth, false, itemIsPublic: false));
    }

    [Fact]
    public void Auth_CanDelete_OnlyWhenAuthenticated()
    {
        Assert.True(AccessControl.CanDelete(SecurityMode.Auth, true));
        Assert.False(AccessControl.CanDelete(SecurityMode.Auth, false));
    }

    [Fact]
    public void Auth_CanTogglePublic_OnlyWhenAuthenticated()
    {
        Assert.True(AccessControl.CanTogglePublic(SecurityMode.Auth, true));
        Assert.False(AccessControl.CanTogglePublic(SecurityMode.Auth, false));
    }

    // ── Mixed mode ────────────────────────────────────────────────────────────

    [Fact]
    public void Mixed_CanUpload_OnlyWhenAuthenticated()
    {
        Assert.True(AccessControl.CanUpload(SecurityMode.Mixed, true));
        Assert.False(AccessControl.CanUpload(SecurityMode.Mixed, false));
    }

    [Fact]
    public void Mixed_CanViewAll_OnlyWhenAuthenticated()
    {
        Assert.True(AccessControl.CanViewAll(SecurityMode.Mixed, true));
        Assert.False(AccessControl.CanViewAll(SecurityMode.Mixed, false));
    }

    [Fact]
    public void Mixed_CanViewPublic_EvenWithoutAuth()
    {
        Assert.True(AccessControl.CanViewPublic(SecurityMode.Mixed, false));
    }

    [Fact]
    public void Mixed_CanDownload_PublicItem_WithoutAuth()
    {
        Assert.True(AccessControl.CanDownload(SecurityMode.Mixed, false, itemIsPublic: true));
    }

    [Fact]
    public void Mixed_CannotDownload_PrivateItem_WithoutAuth()
    {
        Assert.False(AccessControl.CanDownload(SecurityMode.Mixed, false, itemIsPublic: false));
    }

    [Fact]
    public void Mixed_CanDelete_OnlyWhenAuthenticated()
    {
        Assert.True(AccessControl.CanDelete(SecurityMode.Mixed, true));
        Assert.False(AccessControl.CanDelete(SecurityMode.Mixed, false));
    }

    [Fact]
    public void Mixed_CannotTogglePublic_WithoutAuth()
    {
        Assert.False(AccessControl.CanTogglePublic(SecurityMode.Mixed, false));
    }
}
