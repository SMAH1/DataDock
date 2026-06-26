using DataDock.Serialization;

namespace DataDock.Endpoints;

public static class HealthEndpoints
{
    private static readonly string Ver =
        typeof(HealthEndpoints).Assembly.GetName().Version is { } v
            ? $"{v.Major}.{v.Minor}.{v.Build}"
            : "1.0.0";

    public static void Map(WebApplication app)
    {
        app.MapGet("/health", () =>
            Results.Json(new HealthResponse("ok", Ver), AppJsonContext.Default.HealthResponse));
    }
}
