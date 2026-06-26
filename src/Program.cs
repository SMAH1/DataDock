using DataDock.Configuration;
using DataDock.Endpoints;
using DataDock.Middleware;
using DataDock.Serialization;
using DataDock.Services;
using Microsoft.AspNetCore.Authentication.Cookies;

// ── Help ──────────────────────────────────────────────────────────────────────
if (args.Contains("--help") || args.Contains("-h"))
{
    HelpPrinter.Print();
    return;
}

// ── Configuration (step 1–2, 4–5) ────────────────────────────────────────────
var config = ConfigurationLoader.Load(args);
var db = new DatabaseService(config.Storage.DatabasePath);

// Step 3: apply database-stored settings (fills gaps not covered by env/CLI)
ConfigurationLoader.ApplyDatabaseSettings(config, db.GetAllSettings());

// ── Show QR mode ──────────────────────────────────────────────────────────────
if (args.Contains("--show-qr"))
{
    await QrCodeMode.RunAsync(args, config);
    return;
}

// ── DB config mode ────────────────────────────────────────────────────────────
if (args.Contains("--config-db"))
{
    await ConfigDbMode.RunAsync(args, config);
    return;
}

// ── Build application ─────────────────────────────────────────────────────────
var builder = WebApplication.CreateSlimBuilder(args);

// AOT-compatible JSON serialisation
builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default));

// Services
builder.Services.AddSingleton(config);
builder.Services.AddSingleton(db); // DatabaseService
builder.Services.AddSingleton<ItemService>();
builder.Services.AddSingleton<RateLimiter>();

// HttpClient for URL fetching (used by the Download tab)
builder.Services.AddHttpClient("url-fetch", c =>
{
    c.DefaultRequestHeaders.UserAgent.ParseAdd("DataDock/1.0");
    c.Timeout = TimeSpan.FromSeconds(60);
});

// Cookie-based session authentication
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "datadock_session";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = config.Network.UseHttps
            ? CookieSecurePolicy.Always
            : CookieSecurePolicy.None;
        o.ExpireTimeSpan = TimeSpan.FromMinutes(config.Security.SessionMinutes);
        o.SlidingExpiration = true;
        // Return 401/403 JSON instead of redirects
        o.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = 401;
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = 403;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();

// CORS (enabled by default – all origins)
builder.Services.AddCors(o =>
    o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

// Kestrel – HTTP (always) + HTTPS (optional)
builder.WebHost.ConfigureKestrel(k =>
{
    k.ListenAnyIP(config.Network.HttpPort);

    if (config.Network.UseHttps)
    {
        if (!string.IsNullOrWhiteSpace(config.Network.PfxPath) && File.Exists(config.Network.PfxPath))
        {
            k.ListenAnyIP(config.Network.HttpsPort,
                lo => lo.UseHttps(config.Network.PfxPath, config.Network.PfxPassword));
        }
        else
        {
            Console.WriteLine("[WARN] HTTPS requested but PFX file not found or not specified – falling back to HTTP only.");
            config.Network.UseHttps = false;
        }
    }

    // Apply upload size limit at the Kestrel level when a limit is configured
    if (config.Storage.MaxUploadSizeMb > 0)
        k.Limits.MaxRequestBodySize = config.Storage.MaxUploadSizeMb * 1024 * 1024;
    else
        k.Limits.MaxRequestBodySize = null; // unlimited
});

var app = builder.Build();

// Ensure uploads directory exists
var uploadsRoot = Path.GetFullPath(config.Storage.UploadsPath);
Directory.CreateDirectory(uploadsRoot);

// ── Middleware pipeline ───────────────────────────────────────────────────────
app.UseCors();
app.UseMiddleware<IpFilterMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<RateLimitMiddleware>();

// ── Routes ────────────────────────────────────────────────────────────────────
StaticEndpoints.Map(app);
AuthEndpoints.Map(app);
ItemEndpoints.Map(app);
HealthEndpoints.Map(app);

// ── Startup banner ────────────────────────────────────────────────────────────
Console.WriteLine("╔══════════════════════════════════════╗");
Console.WriteLine("║          DataDock  started           ║");
Console.WriteLine("╚══════════════════════════════════════╝");
Console.WriteLine($"  HTTP            → http://0.0.0.0:{config.Network.HttpPort}");
if (config.Network.UseHttps)
    Console.WriteLine($"  HTTPS           → https://0.0.0.0:{config.Network.HttpsPort}");
Console.WriteLine($"  Security mode   → {config.Security.Mode}");
Console.WriteLine($"  Uploads path    → {uploadsRoot}");
Console.WriteLine($"  Database        → {Path.GetFullPath(config.Storage.DatabasePath)}");
Console.WriteLine($"  Max upload      → {(config.Storage.MaxUploadSizeMb == 0 ? "unlimited" : config.Storage.MaxUploadSizeMb + " MB")}");
Console.WriteLine($"  Retention       → {(config.Storage.RetentionDays == 0 ? "disabled" : config.Storage.RetentionDays + " days")}");
Console.WriteLine($"  Allowed IPs     → {(string.IsNullOrWhiteSpace(config.Network.AllowedIps) ? "all" : config.Network.AllowedIps)}");
Console.WriteLine();
Console.WriteLine($"  Open http://localhost:{config.Network.HttpPort} in your browser");
Console.WriteLine();

// ── Retention background worker ───────────────────────────────────────────────
if (config.Storage.RetentionDays > 0)
{
    var itemSvc = app.Services.GetRequiredService<ItemService>();
    _ = Task.Run(async () =>
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromHours(1));
            try { itemSvc.CleanupExpired(config.Storage.RetentionDays, uploadsRoot); }
            catch (Exception ex) { Console.WriteLine($"[WARN] Retention cleanup error: {ex.Message}"); }
        }
    });
}

await app.RunAsync();
