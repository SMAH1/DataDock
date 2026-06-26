using DataDock.Configuration;

namespace DataDock.Services;

/// <summary>
/// Centralised access-control decisions for DataDock security modes.
/// All methods are pure functions – easy to unit-test without any infrastructure.
/// </summary>
public static class AccessControl
{
    // ── Upload ────────────────────────────────────────────────────────────────

    /// <summary>Can this caller upload files or text?</summary>
    public static bool CanUpload(SecurityMode mode, bool isAuthenticated) =>
        mode == SecurityMode.NoAuth || isAuthenticated;

    // ── View list ─────────────────────────────────────────────────────────────

    /// <summary>Can this caller see the full item list (including private items)?</summary>
    public static bool CanViewAll(SecurityMode mode, bool isAuthenticated) =>
        mode == SecurityMode.NoAuth || isAuthenticated;

    /// <summary>Can this caller see the public-items list?</summary>
    public static bool CanViewPublic(SecurityMode mode, bool isAuthenticated) =>
        mode != SecurityMode.Auth || isAuthenticated;

    // ── Download / copy ───────────────────────────────────────────────────────

    /// <summary>Can this caller download or copy the given item?</summary>
    public static bool CanDownload(SecurityMode mode, bool isAuthenticated, bool itemIsPublic)
    {
        if (mode == SecurityMode.NoAuth) return true;
        if (isAuthenticated) return true;
        // Unauthenticated: only allowed for public items in Auth (direct link) or Mixed
        return itemIsPublic && mode != SecurityMode.NoAuth;
    }

    // ── Delete ────────────────────────────────────────────────────────────────

    /// <summary>Can this caller delete any item?</summary>
    public static bool CanDelete(SecurityMode mode, bool isAuthenticated) =>
        mode == SecurityMode.NoAuth || isAuthenticated;

    // ── Toggle public ─────────────────────────────────────────────────────────

    /// <summary>Can this caller change the public/private flag of an item?</summary>
    public static bool CanTogglePublic(SecurityMode mode, bool isAuthenticated) =>
        mode == SecurityMode.NoAuth || isAuthenticated;
}
