using DataDock.Services;

namespace DataDock.Middleware;

/// <summary>
/// Middleware that applies rate-limiting to the TOTP login endpoint
/// to mitigate brute-force attacks.
/// </summary>
public sealed class RateLimitMiddleware
{
    private readonly RequestDelegate _next;
    private readonly RateLimiter _limiter;

    public RateLimitMiddleware(RequestDelegate next, RateLimiter limiter)
    {
        _next = next;
        _limiter = limiter;
    }

    public async Task InvokeAsync(HttpContext ctx)
    {
        if (ctx.Request.Path.StartsWithSegments("/api/auth/totp", StringComparison.OrdinalIgnoreCase)
            && ctx.Request.Method.Equals("POST", StringComparison.OrdinalIgnoreCase))
        {
            var ip = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            if (_limiter.IsLimited(ip))
            {
                ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync("""{"success":false,"message":"Too many login attempts. Try again later."}""");
                return;
            }
        }

        await _next(ctx);
    }
}
