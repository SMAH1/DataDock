using DataDock.Configuration;
using Xunit;

namespace DataDock.Tests;

/// <summary>
/// Tests that ConfigurationLoader applies settings with the correct precedence:
///   CLI > Env vars > DB settings > appsettings.json > Defaults
/// </summary>
public class ConfigurationPrecedenceTests
{
    // ── Default values ────────────────────────────────────────────────────────

    [Fact]
    public void Defaults_AreApplied_WhenNoOtherSourceProvided()
    {
        // Load with no CLI args and no env vars (test isolation assumes clean env)
        var cfg = ConfigurationLoader.Load([]);

        Assert.Equal(6440, cfg.Network.HttpPort);
        Assert.Equal(6441, cfg.Network.HttpsPort);
        Assert.False(cfg.Network.UseHttps);
        Assert.Equal(SecurityMode.NoAuth, cfg.Security.Mode);
        Assert.Equal("./uploads", cfg.Storage.UploadsPath);
        Assert.Equal("./datadock.db", cfg.Storage.DatabasePath);
        Assert.Equal(720, cfg.Security.SessionMinutes);
        Assert.Equal(0, cfg.Storage.RetentionDays);
        Assert.Equal(0, cfg.Storage.MaxUploadSizeMb);
    }

    // ── CLI overrides defaults ────────────────────────────────────────────────

    [Fact]
    public void Cli_HttpPort_Overrides_Default()
    {
        var cfg = ConfigurationLoader.Load(["--port", "9090"]);
        Assert.Equal(9090, cfg.Network.HttpPort);
    }

    [Fact]
    public void Cli_HttpsPort_Overrides_Default()
    {
        var cfg = ConfigurationLoader.Load(["--https-port", "9443"]);
        Assert.Equal(9443, cfg.Network.HttpsPort);
    }

    [Fact]
    public void Cli_SecurityMode_Auth_Parsed()
    {
        var cfg = ConfigurationLoader.Load(["--security-mode", "Auth"]);
        Assert.Equal(SecurityMode.Auth, cfg.Security.Mode);
    }

    [Fact]
    public void Cli_NoAuth_Switch_SetsNoAuth()
    {
        var cfg = ConfigurationLoader.Load(["--security-mode", "Auth", "--no-auth"]);
        // --no-auth comes last so it wins
        Assert.Equal(SecurityMode.NoAuth, cfg.Security.Mode);
    }

    [Fact]
    public void Cli_TotpSecret_IsSet()
    {
        var cfg = ConfigurationLoader.Load(["--totp-secret", "MYSECRET"]);
        Assert.Equal("MYSECRET", cfg.Security.TotpSecret);
    }

    [Fact]
    public void Cli_MaxUploadSizeMb_IsSet()
    {
        var cfg = ConfigurationLoader.Load(["--max-upload-size-mb", "50"]);
        Assert.Equal(50L, cfg.Storage.MaxUploadSizeMb);
    }

    // ── DB settings fill gaps ─────────────────────────────────────────────────

    [Fact]
    public void DbSettings_FillGaps_LeftByDefaults()
    {
        var cfg = ConfigurationLoader.Load([]);
        var db = new Dictionary<string, string> { ["SessionMinutes"] = "1440" };

        ConfigurationLoader.ApplyDatabaseSettings(cfg, db);

        Assert.Equal(1440, cfg.Security.SessionMinutes);
    }

    [Fact]
    public void DbSettings_DoNotOverride_CliValue()
    {
        // CLI sets port to 8080
        var cliArgs = new[] { "--port", "8080" };
        var cfg = ConfigurationLoader.Load(cliArgs);
        var db = new Dictionary<string, string> { ["HttpPort"] = "1234" };

        // Pass the same CLI args explicitly so test runner args don't interfere
        ConfigurationLoader.ApplyDatabaseSettings(cfg, db, cliArgs);

        // CLI must win
        Assert.Equal(8080, cfg.Network.HttpPort);
    }

    // ── MaxUploadSizeMb = 0 means unlimited ───────────────────────────────────

    [Fact]
    public void MaxUploadSizeMb_Zero_MeansUnlimited()
    {
        var cfg = ConfigurationLoader.Load([]);
        Assert.Equal(0L, cfg.Storage.MaxUploadSizeMb);
        // Application interprets 0 as "no limit"
        bool isUnlimited = cfg.Storage.MaxUploadSizeMb == 0;
        Assert.True(isUnlimited);
    }

    [Fact]
    public void MaxUploadSizeMb_NonZero_MeansLimited()
    {
        var cfg = ConfigurationLoader.Load(["--max-upload-size-mb", "100"]);
        Assert.True(cfg.Storage.MaxUploadSizeMb > 0);
    }
}
