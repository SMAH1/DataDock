namespace DataDock.Configuration;

/// <summary>Security operating modes for DataDock.</summary>
public enum SecurityMode
{
    /// <summary>Fully open – no authentication required.</summary>
    NoAuth,

    /// <summary>All operations require TOTP authentication.
    /// Admin can mark items as public for anonymous download via direct link.</summary>
    Auth,

    /// <summary>Authenticated users have full access.
    /// Anonymous users can view and download items marked public.</summary>
    Mixed
}

/// <summary>Runtime configuration – merged from all sources at startup.</summary>
public sealed class AppSettings
{
    public NetworkSettings Network { get; set; } = new();
    public SecuritySettings Security { get; set; } = new();
    public StorageSettings Storage { get; set; } = new();

    // ── Network ──────────────────────────────────────────────────────────────
    public sealed class NetworkSettings
    {
        public int HttpPort { get; set; } = 6440;
        public int HttpsPort { get; set; } = 6441;
        public bool UseHttps { get; set; } = false;
        public string PfxPath { get; set; } = string.Empty;
        public string PfxPassword { get; set; } = string.Empty;

        /// <summary>
        /// Comma-separated list of allowed client IPs or CIDR ranges.
        /// Supports IPv4 and IPv6 single addresses and CIDR notation.
        /// Loopback addresses (127.0.0.1 and ::1) are always allowed.
        /// Empty string means allow all.
        /// Example: "192.168.1.0/24, 10.0.0.5, 2001:db8::/32"
        /// </summary>
        public string AllowedIps { get; set; } = string.Empty;
    }

    // ── Security ─────────────────────────────────────────────────────────────
    public sealed class SecuritySettings
    {
        public SecurityMode Mode { get; set; } = SecurityMode.NoAuth;
        public string TotpSecret { get; set; } = string.Empty;
        public int TotpPeriod { get; set; } = 30;   // seconds per time period
        public int TotpDigits { get; set; } = 6;    // OTP code length
        public int SessionMinutes { get; set; } = 720;  // 12 hours
    }

    // ── Storage ──────────────────────────────────────────────────────────────
    public sealed class StorageSettings
    {
        public string UploadsPath { get; set; } = "./uploads";
        public string DatabasePath { get; set; } = "./datadock.db";
        public long MaxUploadSizeMb { get; set; } = 0;   // 0 = unlimited
        public int RetentionDays { get; set; } = 0;      // 0 = no auto-delete
    }
}
