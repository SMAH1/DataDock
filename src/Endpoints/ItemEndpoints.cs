using DataDock.Configuration;
using DataDock.Models;
using DataDock.Serialization;
using DataDock.Services;

namespace DataDock.Endpoints;

public static class ItemEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/items", GetItems);
        app.MapPost("/api/items/file", UploadFile);
        app.MapPost("/api/items/text", PostText);
        app.MapPost("/api/items/url", FetchUrl);
        app.MapGet("/api/items/{id}/download", Download);
        app.MapGet("/api/items/{id}/text", GetText);
        app.MapDelete("/api/items/{id}", Delete);
        app.MapPost("/api/items/{id}/public", SetPublic);
    }

    // ── GET /api/items ────────────────────────────────────────────────────────

    private static IResult GetItems(HttpContext ctx, ItemService svc, AppSettings cfg)
    {
        var isAuth = ctx.User.Identity?.IsAuthenticated == true;

        IEnumerable<DockItem> items;
        if (AccessControl.CanViewAll(cfg.Security.Mode, isAuth))
            items = svc.GetAllItems();
        else if (AccessControl.CanViewPublic(cfg.Security.Mode, isAuth))
            items = svc.GetPublicItems();
        else
            return Results.Json(new ApiResult(false, "Unauthorized."), AppJsonContext.Default.ApiResult, statusCode: 401);

        var dtos = items.OrderByDescending(i => i.CreatedAt).ToArray();
        return Results.Json(dtos, AppJsonContext.Default.DockItemArray);
    }

    // ── POST /api/items/file ──────────────────────────────────────────────────

    private static async Task<IResult> UploadFile(
        HttpContext ctx, ItemService svc, AppSettings cfg, CancellationToken ct)
    {
        var isAuth = ctx.User.Identity?.IsAuthenticated == true;
        if (!AccessControl.CanUpload(cfg.Security.Mode, isAuth))
            return Results.Json(new ApiResult(false, "Unauthorized."), AppJsonContext.Default.ApiResult, statusCode: 401);

        if (!ctx.Request.HasFormContentType)
            return Results.Json(new ApiResult(false, "Expected multipart/form-data."),
                                AppJsonContext.Default.ApiResult, statusCode: 400);

        IFormFile? file;
        try
        {
            var form = await ctx.Request.ReadFormAsync(ct);
            file = form.Files.GetFile("file");
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == 413)
        {
            return Results.Json(new ApiResult(false, "File too large."),
                                AppJsonContext.Default.ApiResult, statusCode: 413);
        }

        if (file is null)
            return Results.Json(new ApiResult(false, "No file provided."),
                                AppJsonContext.Default.ApiResult, statusCode: 400);

        // Enforce size limit
        if (cfg.Storage.MaxUploadSizeMb > 0 && file.Length > cfg.Storage.MaxUploadSizeMb * 1024 * 1024)
            return Results.Json(
                new ApiResult(false, $"File exceeds the {cfg.Storage.MaxUploadSizeMb} MB limit."),
                AppJsonContext.Default.ApiResult, statusCode: 413);

        await using var stream = file.OpenReadStream();
        var item = await svc.SaveFileAsync(stream, file.FileName, file.ContentType, file.Length, ct);
        return Results.Json(item, AppJsonContext.Default.DockItem, statusCode: 201);
    }

    // ── POST /api/items/url ───────────────────────────────────────────────────

    private static async Task<IResult> FetchUrl(
        UrlRequest req, HttpContext ctx, ItemService svc, AppSettings cfg,
        IHttpClientFactory httpClientFactory, CancellationToken ct)
    {
        var isAuth = ctx.User.Identity?.IsAuthenticated == true;
        if (!AccessControl.CanUpload(cfg.Security.Mode, isAuth))
            return Results.Json(new ApiResult(false, "Unauthorized."), AppJsonContext.Default.ApiResult, statusCode: 401);

        if (string.IsNullOrWhiteSpace(req.Url))
            return Results.Json(new ApiResult(false, "URL is required."),
                                AppJsonContext.Default.ApiResult, statusCode: 400);

        if (!Uri.TryCreate(req.Url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return Results.Json(new ApiResult(false, "Only http/https URLs are supported."),
                                AppJsonContext.Default.ApiResult, statusCode: 400);

        long maxBytes = cfg.Storage.MaxUploadSizeMb > 0
            ? cfg.Storage.MaxUploadSizeMb * 1024L * 1024L
            : 512L * 1024 * 1024; // default 512 MB

        try
        {
            var item = await svc.FetchUrlAsync(req.Url, httpClientFactory, maxBytes, ct);
            return Results.Json(item, AppJsonContext.Default.DockItem, statusCode: 201);
        }
        catch (HttpRequestException ex)
        {
            return Results.Json(new ApiResult(false, $"Could not fetch URL: {ex.Message}"),
                                AppJsonContext.Default.ApiResult, statusCode: 502);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Json(new ApiResult(false, ex.Message),
                                AppJsonContext.Default.ApiResult, statusCode: 413);
        }
    }

    // ── POST /api/items/text ──────────────────────────────────────────────────

    private static IResult PostText(
        TextRequest req, HttpContext ctx, ItemService svc, AppSettings cfg)
    {
        var isAuth = ctx.User.Identity?.IsAuthenticated == true;
        if (!AccessControl.CanUpload(cfg.Security.Mode, isAuth))
            return Results.Json(new ApiResult(false, "Unauthorized."), AppJsonContext.Default.ApiResult, statusCode: 401);

        if (string.IsNullOrWhiteSpace(req.Content))
            return Results.Json(new ApiResult(false, "Content is empty."),
                                AppJsonContext.Default.ApiResult, statusCode: 400);

        var item = svc.SaveText(req.Content);
        return Results.Json(item, AppJsonContext.Default.DockItem, statusCode: 201);
    }

    // ── GET /api/items/{id}/download ──────────────────────────────────────────

    private static IResult Download(Guid id, HttpContext ctx, ItemService svc, AppSettings cfg)
    {
        var isAuth = ctx.User.Identity?.IsAuthenticated == true;
        var item = svc.GetItem(id);
        if (item is null) return Results.NotFound();

        if (!AccessControl.CanDownload(cfg.Security.Mode, isAuth, item.IsPublic))
            return Results.Json(new ApiResult(false, "Unauthorized."), AppJsonContext.Default.ApiResult, statusCode: 401);

        var stream = svc.OpenReadStream(item);
        if (stream is null) return Results.NotFound();

        var downloadName = item.Type == ItemType.Text
            ? $"datadock-{id:N}.txt"
            : item.FileName;

        return Results.File(stream, item.ContentType,
            fileDownloadName: downloadName,
            enableRangeProcessing: true);
    }

    // ── GET /api/items/{id}/text ──────────────────────────────────────────────

    private static IResult GetText(Guid id, HttpContext ctx, ItemService svc, AppSettings cfg)
    {
        var isAuth = ctx.User.Identity?.IsAuthenticated == true;
        var item = svc.GetItem(id);
        if (item is null) return Results.NotFound();
        if (item.Type != ItemType.Text)
            return Results.Json(new ApiResult(false, "Item is not a text entry."),
                                AppJsonContext.Default.ApiResult, statusCode: 400);

        if (!AccessControl.CanDownload(cfg.Security.Mode, isAuth, item.IsPublic))
            return Results.Json(new ApiResult(false, "Unauthorized."), AppJsonContext.Default.ApiResult, statusCode: 401);

        var content = svc.ReadTextContent(item);
        return content is null
            ? Results.NotFound()
            : Results.Text(content, "text/plain; charset=utf-8");
    }

    // ── DELETE /api/items/{id} ────────────────────────────────────────────────

    private static IResult Delete(Guid id, HttpContext ctx, ItemService svc, AppSettings cfg)
    {
        var isAuth = ctx.User.Identity?.IsAuthenticated == true;
        if (!AccessControl.CanDelete(cfg.Security.Mode, isAuth))
            return Results.Json(new ApiResult(false, "Unauthorized."), AppJsonContext.Default.ApiResult, statusCode: 401);

        return svc.DeleteItem(id)
            ? Results.Json(new ApiResult(true, "Deleted."), AppJsonContext.Default.ApiResult)
            : Results.NotFound();
    }

    // ── POST /api/items/{id}/public ───────────────────────────────────────────

    private static IResult SetPublic(
        Guid id, TogglePublicRequest req, HttpContext ctx, ItemService svc, AppSettings cfg)
    {
        var isAuth = ctx.User.Identity?.IsAuthenticated == true;
        if (!AccessControl.CanTogglePublic(cfg.Security.Mode, isAuth))
            return Results.Json(new ApiResult(false, "Unauthorized."), AppJsonContext.Default.ApiResult, statusCode: 401);

        return svc.TogglePublic(id, req.IsPublic)
            ? Results.Json(new ApiResult(true, $"Item is now {(req.IsPublic ? "public" : "private")}."),
                           AppJsonContext.Default.ApiResult)
            : Results.NotFound();
    }

}
