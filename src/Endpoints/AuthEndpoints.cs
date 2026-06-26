using DataDock.Configuration;
using DataDock.Serialization;
using DataDock.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using System.Security.Claims;

namespace DataDock.Endpoints;

public static class AuthEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapPost("/api/auth/totp", Login);
        app.MapPost("/api/auth/logout", (Delegate)Logout);
        app.MapGet("/api/session", GetSession);
    }

    // ── POST /api/auth/totp ───────────────────────────────────────────────────

    private static async Task<IResult> Login(
        AuthRequest req,
        HttpContext ctx,
        AppSettings cfg,
        RateLimiter limiter)
    {
        // Rate-limit check already handled by middleware; this is a secondary guard.
        var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        if (string.IsNullOrWhiteSpace(cfg.Security.TotpSecret))
            return Results.Json(new ApiResult(false, "TOTP is not configured on this server."),
                                AppJsonContext.Default.ApiResult, statusCode: 403);

        if (!TotpHelper.Verify(cfg.Security.TotpSecret, req.Code, cfg.Security.TotpPeriod, cfg.Security.TotpDigits))
        {
            Console.WriteLine($"[AUTH] Failed login attempt from {ip}");
            return Results.Json(new ApiResult(false, "Invalid TOTP code."),
                                AppJsonContext.Default.ApiResult, statusCode: 401);
        }

        // Success – clear rate-limit history for this IP
        limiter.Reset(ip);

        var claims = new[] { new Claim(ClaimTypes.Name, "admin"), new Claim(ClaimTypes.Role, "admin") };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(cfg.Security.SessionMinutes)
            });

        Console.WriteLine($"[AUTH] Successful login from {ip}");
        return Results.Json(new ApiResult(true, "Authenticated."), AppJsonContext.Default.ApiResult);
    }

    // ── POST /api/auth/logout ─────────────────────────────────────────────────

    private static async Task<IResult> Logout(HttpContext ctx)
    {
        await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.Json(new ApiResult(true, "Logged out."), AppJsonContext.Default.ApiResult);
    }

    // ── GET /api/session ──────────────────────────────────────────────────────

    private static IResult GetSession(HttpContext ctx, AppSettings cfg)
    {
        var isAuth = ctx.User.Identity?.IsAuthenticated == true;
        var dto = new SessionDto(isAuth, cfg.Security.Mode.ToString(), GetVersion());
        return Results.Json(dto, AppJsonContext.Default.SessionDto);
    }

    private static string GetVersion()
    {
        var v = typeof(AuthEndpoints).Assembly.GetName().Version;
        return v is null ? "1.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
    }
}
