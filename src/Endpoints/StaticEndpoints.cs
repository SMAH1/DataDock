using DataDock.Serialization;
using System.Reflection;
using System.Text.Json;

namespace DataDock.Endpoints;

/// <summary>
/// Serves the embedded SPA (index.html, styles.css, app.js) and locale files from within the binary.
/// </summary>
public static class StaticEndpoints
{
    private static readonly Assembly Asm = Assembly.GetExecutingAssembly();
    private const string LocalePrefix = "DataDock.wwwroot.locales.";

    // Built once at startup from embedded locale resources
    private static readonly string LocaleIndexJson = BuildLocaleIndex();
    private static readonly byte[] LocaleIndexBytes = System.Text.Encoding.UTF8.GetBytes(LocaleIndexJson);

    private static string BuildLocaleIndex()
    {
        const string suffix = ".json";
        var entries = Asm.GetManifestResourceNames()
            .Where(n => n.StartsWith(LocalePrefix) && n.EndsWith(suffix))
            .Select(n =>
            {
                var code = n[LocalePrefix.Length..^suffix.Length];
                using var stream = Asm.GetManifestResourceStream(n);
                if (stream is null) return null;
                try
                {
                    var doc = JsonDocument.Parse(stream);
                    var displayName = doc.RootElement
                        .GetProperty("meta")
                        .GetProperty("name")
                        .GetString() ?? code;
                    return new LocaleEntry(code, displayName);
                }
                catch { return new LocaleEntry(code, code); }
            })
            .Where(e => e is not null)
            .OrderBy(e => e!.Code)
            .ToArray();

        return JsonSerializer.Serialize(entries!, AppJsonContext.Default.LocaleEntryArray);
    }

    public static void Map(WebApplication app)
    {
        app.MapGet("/", (HttpResponse response) => ServeEmbedded(response, "DataDock.wwwroot.index.html", "text/html; charset=utf-8"));
        app.MapGet("/index.html", (HttpResponse response) => ServeEmbedded(response, "DataDock.wwwroot.index.html", "text/html; charset=utf-8"));
        app.MapGet("/styles.css", (HttpResponse response) => ServeEmbedded(response, "DataDock.wwwroot.styles.css", "text/css"));
        app.MapGet("/app.js", (HttpResponse response) => ServeEmbedded(response, "DataDock.wwwroot.app.js", "application/javascript; charset=utf-8"));

        // SVG icons
        app.MapGet("/images/{file}", (HttpResponse response, string file) =>
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(file, @"^[a-zA-Z0-9_-]+\.svg$"))
                return Results.BadRequest();
            return ServeEmbedded(response, $"DataDock.wwwroot.images.{file}", "image/svg+xml");
        });

        // Pre-built locale index
        app.MapGet("/locales/index.json", (HttpResponse response) =>
            Results.Bytes(LocaleIndexBytes, "application/json; charset=utf-8"));

        // Individual locale — served directly from embedded resources
        app.MapGet("/locales/{lang}.json", (HttpResponse response, string lang) =>
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(lang, @"^[a-zA-Z]{2,10}$"))
                return Results.BadRequest();
            return ServeEmbedded(response, $"{LocalePrefix}{lang.ToLowerInvariant()}.json", "application/json; charset=utf-8");
        });
    }

    private static IResult ServeEmbedded(HttpResponse response, string resourceName, string contentType)
    {
#if SERVE_FROM_DISK
        response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
        response.Headers.Pragma = "no-cache";
        response.Headers.Expires = "0";

        var filePath = ResourceNameToFilePath(resourceName);
        if (filePath is null || !File.Exists(filePath))
        {
            Console.WriteLine($"[WARN] Static file not found on disk: {filePath ?? resourceName}");
            return Results.NotFound();
        }
        // Read fresh from disk on every request so UI changes are visible immediately
        var bytes = File.ReadAllBytes(filePath);
        return Results.Bytes(bytes, contentType);
#else
        var stream = Asm.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            Console.WriteLine($"[WARN] Embedded resource not found: {resourceName}");
            return Results.NotFound();
        }
        return Results.Stream(stream, contentType);
#endif
    }

#if SERVE_FROM_DISK
    // Resolves "DataDock.wwwroot.locales.en.json" → "<project>/wwwroot/locales/en.json"
    private static readonly string WwwrootDir = Path.Combine(
        Path.GetDirectoryName(Asm.Location) ?? AppContext.BaseDirectory,
        "..", "..", "..", "wwwroot");

    private static string? ResourceNameToFilePath(string resourceName)
    {
        const string prefix = "DataDock.wwwroot.";
        if (!resourceName.StartsWith(prefix)) return null;
        // Replace dots with path separators, but keep the file extension dot
        var relative = resourceName[prefix.Length..];
        var lastDot = relative.LastIndexOf('.');
        if (lastDot < 0) return null;
        var withSlashes = relative[..lastDot].Replace('.', Path.DirectorySeparatorChar)
                          + relative[lastDot..];
        return Path.GetFullPath(Path.Combine(WwwrootDir, withSlashes));
    }
#endif
}
