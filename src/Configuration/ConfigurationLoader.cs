using System.Text.Json;

namespace DataDock.Configuration;

/// <summary>
/// Merges configuration from all sources in priority order (highest → lowest):
///   1. CLI arguments
///   2. Environment variables  (DATADOCK_* prefix)
///   3. Database settings      (applied later via ApplyDatabaseSettings)
///   4. appsettings.json
///   5. Built-in defaults      (values already set in AppSettings properties)
/// </summary>
public static class ConfigurationLoader
{
    // ── Public entry ─────────────────────────────────────────────────────────

    /// <summary>
    /// Returns an AppSettings populated from appsettings.json + env vars + CLI.
    /// Database-stored settings are applied later via <see cref="ApplyDatabaseSettings"/>.
    /// </summary>
    public static AppSettings Load(string[] args)
    {
        var cfg = new AppSettings();                 // step 5: defaults
        ApplyJson(cfg);                              // step 4: appsettings.json
        ApplyEnvironment(cfg);                       // step 2: env vars
        ApplyCli(cfg, args);                         // step 1: CLI
        return cfg;
    }

    /// <summary>
    /// Applies settings loaded from the database (step 3).
    /// Only values that were NOT already overridden by env vars or CLI are updated.
    /// Call this after the initial Load() and after the database is opened.
    /// </summary>
    /// <summary>Overload used by <c>Program.cs</c> which re-uses the original CLI args.</summary>
    public static void ApplyDatabaseSettings(AppSettings cfg, IReadOnlyDictionary<string, string> dbSettings)
        => ApplyDatabaseSettings(cfg, dbSettings, System.Environment.GetCommandLineArgs()[1..]);

    /// <summary>Overload with explicit args – useful for unit testing.</summary>
    public static void ApplyDatabaseSettings(
        AppSettings cfg,
        IReadOnlyDictionary<string, string> dbSettings,
        string[] cliArgs)
    {
        // We apply DB values only when env+CLI left the value at its default level.
        // Strategy: re-start from defaults+json, then apply DB, then re-apply env+CLI.
        void TryApply(string key, Action<string> apply)
        {
            if (dbSettings.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v))
                apply(v);
        }

        // Re-create a fresh config: baseline → DB → env → CLI
        var fresh = new AppSettings();
        ApplyJson(fresh);

        TryApply("HttpPort", v => { if (int.TryParse(v, out var i)) fresh.Network.HttpPort = i; });
        TryApply("HttpsPort", v => { if (int.TryParse(v, out var i)) fresh.Network.HttpsPort = i; });
        TryApply("UseHttps", v => { if (bool.TryParse(v, out var b)) fresh.Network.UseHttps = b; });
        TryApply("SecurityMode", v => { if (Enum.TryParse<SecurityMode>(v, true, out var m)) fresh.Security.Mode = m; });
        TryApply("TotpSecret", v => fresh.Security.TotpSecret = v);
        TryApply("PfxPath", v => fresh.Network.PfxPath = v);
        TryApply("PfxPassword", v => fresh.Network.PfxPassword = v);
        TryApply("MaxUploadSizeMb", v => { if (long.TryParse(v, out var l)) fresh.Storage.MaxUploadSizeMb = l; });
        TryApply("UploadsPath", v => fresh.Storage.UploadsPath = v);
        TryApply("DatabasePath", v => fresh.Storage.DatabasePath = v);
        TryApply("SessionMinutes", v => { if (int.TryParse(v, out var i)) fresh.Security.SessionMinutes = i; });
        TryApply("RetentionDays", v => { if (int.TryParse(v, out var i)) fresh.Storage.RetentionDays = i; });
        TryApply("AllowedIps", v => fresh.Network.AllowedIps = v);

        ApplyEnvironment(fresh);
        ApplyCli(fresh, cliArgs);

        // Copy back into the original cfg object (same reference used everywhere)
        cfg.Network = fresh.Network;
        cfg.Security = fresh.Security;
        cfg.Storage = fresh.Storage;
    }

    // ── Private helpers ───────────────────────────────────────────────────────

    private static void ApplyJson(AppSettings cfg)
    {
        // Search in the current directory and the executable directory
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
            Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json")
        };

        foreach (var path in candidates)
        {
            if (!File.Exists(path)) continue;
            try
            {
                var json = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("Network", out var net))
                {
                    TryGetInt(net, "HttpPort", v => cfg.Network.HttpPort = v);
                    TryGetInt(net, "HttpsPort", v => cfg.Network.HttpsPort = v);
                    TryGetBool(net, "UseHttps", v => cfg.Network.UseHttps = v);
                    TryGetStr(net, "PfxPath", v => cfg.Network.PfxPath = v);
                    TryGetStr(net, "PfxPassword", v => cfg.Network.PfxPassword = v);
                    TryGetStrAllowEmpty(net, "AllowedIps", v => cfg.Network.AllowedIps = v);
                }

                if (root.TryGetProperty("Security", out var sec))
                {
                    TryGetEnum(sec, "Mode", v => cfg.Security.Mode = v);
                    TryGetStr(sec, "TotpSecret", v => cfg.Security.TotpSecret = v);
                    TryGetInt(sec, "TotpPeriod", v => cfg.Security.TotpPeriod = v);
                    TryGetInt(sec, "TotpDigits", v => cfg.Security.TotpDigits = v);
                    TryGetInt(sec, "SessionMinutes", v => cfg.Security.SessionMinutes = v);
                }

                if (root.TryGetProperty("Storage", out var storage))
                {
                    TryGetStr(storage, "UploadsPath", v => cfg.Storage.UploadsPath = v);
                    TryGetStr(storage, "DatabasePath", v => cfg.Storage.DatabasePath = v);
                    TryGetLong(storage, "MaxUploadSizeMb", v => cfg.Storage.MaxUploadSizeMb = v);
                    TryGetInt(storage, "RetentionDays", v => cfg.Storage.RetentionDays = v);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[WARN] Could not parse {path}: {ex.Message}");
            }
            break; // use the first file found
        }
    }

    private static void ApplyEnvironment(AppSettings cfg)
    {
        string? E(string key) => System.Environment.GetEnvironmentVariable("DATADOCK_" + key);

        if (E("HTTP_PORT") is { } hp && int.TryParse(hp, out var hpi)) cfg.Network.HttpPort = hpi;
        if (E("HTTPS_PORT") is { } hsp && int.TryParse(hsp, out var hspi)) cfg.Network.HttpsPort = hspi;
        if (E("USE_HTTPS") is { } uh && bool.TryParse(uh, out var uhb)) cfg.Network.UseHttps = uhb;
        if (E("SECURITY_MODE") is { } sm && Enum.TryParse<SecurityMode>(sm, true, out var smv)) cfg.Security.Mode = smv;
        if (E("TOTP_SECRET") is { } ts && !string.IsNullOrWhiteSpace(ts)) cfg.Security.TotpSecret = ts;
        if (E("PFX_PATH") is { } pp && !string.IsNullOrWhiteSpace(pp)) cfg.Network.PfxPath = pp;
        if (E("PFX_PASSWORD") is { } ppw && !string.IsNullOrWhiteSpace(ppw)) cfg.Network.PfxPassword = ppw;
        if (E("MAX_UPLOAD_SIZE_MB") is { } mu && long.TryParse(mu, out var mul)) cfg.Storage.MaxUploadSizeMb = mul;
        if (E("ALLOWED_IPS") is { } ai) cfg.Network.AllowedIps = ai;
    }

    private static void ApplyCli(AppSettings cfg, string[] args)
    {
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port" when i + 1 < args.Length && int.TryParse(args[++i], out var v):
                    cfg.Network.HttpPort = v; break;
                case "--https-port" when i + 1 < args.Length && int.TryParse(args[++i], out var v):
                    cfg.Network.HttpsPort = v; break;
                case "--use-https" when i + 1 < args.Length && bool.TryParse(args[++i], out var v):
                    cfg.Network.UseHttps = v; break;
                case "--totp-secret" when i + 1 < args.Length:
                    cfg.Security.TotpSecret = args[++i]; break;
                case "--security-mode" when i + 1 < args.Length && Enum.TryParse<SecurityMode>(args[++i], true, out var v):
                    cfg.Security.Mode = v; break;
                case "--no-auth":
                    cfg.Security.Mode = SecurityMode.NoAuth; break;
                case "--pfx-path" when i + 1 < args.Length:
                    cfg.Network.PfxPath = args[++i]; break;
                case "--pfx-password" when i + 1 < args.Length:
                    cfg.Network.PfxPassword = args[++i]; break;
                case "--max-upload-size-mb" when i + 1 < args.Length && long.TryParse(args[++i], out var v):
                    cfg.Storage.MaxUploadSizeMb = v; break;
                case "--allowed-ips" when i + 1 < args.Length:
                    cfg.Network.AllowedIps = args[++i]; break;
            }
        }
    }

    // ── JsonElement helpers ───────────────────────────────────────────────────

    private static void TryGetInt(JsonElement root, string key, Action<int> set)
    {
        if (root.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt32(out var v)) set(v);
    }

    private static void TryGetLong(JsonElement root, string key, Action<long> set)
    {
        if (root.TryGetProperty(key, out var el) && el.ValueKind == JsonValueKind.Number
            && el.TryGetInt64(out var v)) set(v);
    }

    private static void TryGetBool(JsonElement root, string key, Action<bool> set)
    {
        if (root.TryGetProperty(key, out var el)
            && el.ValueKind is JsonValueKind.True or JsonValueKind.False)
            set(el.GetBoolean());
    }

    private static void TryGetStr(JsonElement root, string key, Action<string> set)
    {
        if (root.TryGetProperty(key, out var el)
            && el.ValueKind == JsonValueKind.String
            && el.GetString() is { Length: > 0 } s)
            set(s);
    }

    /// <summary>Like TryGetStr but also accepts empty strings (used for fields that can be explicitly cleared).</summary>
    private static void TryGetStrAllowEmpty(JsonElement root, string key, Action<string> set)
    {
        if (root.TryGetProperty(key, out var el)
            && el.ValueKind == JsonValueKind.String
            && el.GetString() is { } s)
            set(s);
    }

    private static void TryGetEnum(JsonElement root, string key, Action<SecurityMode> set)
    {
        if (root.TryGetProperty(key, out var el)
            && el.ValueKind == JsonValueKind.String
            && el.GetString() is { } s
            && Enum.TryParse<SecurityMode>(s, true, out var v))
            set(v);
    }
}
