using DataDock.Configuration;
using DataDock.Models;
using System.Security.Cryptography;

namespace DataDock.Services;

/// <summary>
/// Business logic for managing dock items (files and texts).
/// </summary>
public sealed class ItemService
{
    private readonly DatabaseService _db;
    private readonly AppSettings _config;

    /// <summary>Inline text threshold: texts larger than this are stored as files.</summary>
    private const int InlineTextMaxBytes = 4 * 1024; // 4 KB

    public ItemService(DatabaseService db, AppSettings config)
    {
        _db = db;
        _config = config;
    }

    private string UploadsRoot => Path.GetFullPath(_config.Storage.UploadsPath);

    // ── URL download ──────────────────────────────────────────────────────────

    public async Task<DockItem> FetchUrlAsync(
        string sourceUrl,
        IHttpClientFactory httpClientFactory,
        long maxSizeBytes,
        CancellationToken ct = default)
    {
        var uri = new Uri(sourceUrl);

        // Derive a safe file name from the URL path, fallback to "download"
        var urlFileName = Path.GetFileName(uri.LocalPath);
        if (string.IsNullOrWhiteSpace(urlFileName)) urlFileName = "download";
        var safeName = FileNameSanitizer.Sanitize(urlFileName);

        var id = Guid.NewGuid();
        var itemDir = Path.Combine(UploadsRoot, id.ToString());
        Directory.CreateDirectory(itemDir);

        var filePath = Path.Combine(itemDir, safeName);
        FileNameSanitizer.EnsureUnderBase(UploadsRoot, filePath);

        var client = httpClientFactory.CreateClient("url-fetch");

        using var response = await client.GetAsync(sourceUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        var contentType = response.Content.Headers.ContentType?.MediaType
                          ?? "application/octet-stream";

        // If the URL has no useful file extension, try Content-Disposition header
        var cdFilename = response.Content.Headers.ContentDisposition?.FileNameStar
                         ?? response.Content.Headers.ContentDisposition?.FileName;
        if (!string.IsNullOrWhiteSpace(cdFilename))
        {
            var cdSafe = FileNameSanitizer.Sanitize(cdFilename.Trim('"'));
            if (!string.IsNullOrWhiteSpace(cdSafe))
            {
                safeName = cdSafe;
                filePath = Path.Combine(itemDir, safeName);
                FileNameSanitizer.EnsureUnderBase(UploadsRoot, filePath);
            }
        }

        string sha256;
        long actualSize;

        await using (var httpStream = await response.Content.ReadAsStreamAsync(ct))
        using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None,
                                       bufferSize: 81920, useAsync: true))
        using (var sha = SHA256.Create())
        await using (var cs = new CryptoStream(fs, sha, CryptoStreamMode.Write))
        {
            var buf = new byte[81920];
            long totalRead = 0;
            int read;
            while ((read = await httpStream.ReadAsync(buf, ct)) > 0)
            {
                totalRead += read;
                if (totalRead > maxSizeBytes)
                    throw new InvalidOperationException($"Download exceeds the size limit of {maxSizeBytes} bytes.");
                await cs.WriteAsync(buf.AsMemory(0, read), ct);
            }
            await cs.FlushFinalBlockAsync(ct);
            actualSize = fs.Length;
            sha256 = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
        }

        var item = new DockItem
        {
            Id = id,
            Type = ItemType.Download,
            FileName = safeName,
            RelativePath = Path.Combine(id.ToString(), safeName),
            SourceUrl = sourceUrl,
            Size = actualSize,
            ContentType = contentType,
            Sha256 = sha256,
            CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };

        _db.InsertItem(item);
        Console.WriteLine($"[INFO] Fetched URL id={id}  url={sourceUrl}  size={actualSize}  sha256={sha256[..16]}…");
        return item;
    }

    // ── File upload ───────────────────────────────────────────────────────────

    public async Task<DockItem> SaveFileAsync(
        Stream data,
        string originalName,
        string contentType,
        long? declaredSize,
        CancellationToken ct = default)
    {
        var safeName = FileNameSanitizer.Sanitize(originalName);
        var id = Guid.NewGuid();
        var itemDir = Path.Combine(UploadsRoot, id.ToString());
        Directory.CreateDirectory(itemDir);

        var filePath = Path.Combine(itemDir, safeName);
        FileNameSanitizer.EnsureUnderBase(UploadsRoot, filePath);

        string sha256;
        long actualSize;

        using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None,
                                       bufferSize: 81920, useAsync: true))
        using (var sha = SHA256.Create())
        using (var cs = new CryptoStream(fs, sha, CryptoStreamMode.Write))
        {
            await data.CopyToAsync(cs, ct);
            await cs.FlushFinalBlockAsync(ct);
            actualSize = fs.Length;
            sha256 = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
        }

        var item = new DockItem
        {
            Id = id,
            Type = ItemType.File,
            FileName = safeName,
            RelativePath = Path.Combine(id.ToString(), safeName),
            Size = actualSize,
            ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            Sha256 = sha256,
            CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };

        _db.InsertItem(item);
        Console.WriteLine($"[INFO] Saved file  id={id}  name={safeName}  size={actualSize}  sha256={sha256[..16]}…");
        return item;
    }

    // ── Text storage ──────────────────────────────────────────────────────────

    public DockItem SaveText(string content)
    {
        var id = Guid.NewGuid();
        var bytes = System.Text.Encoding.UTF8.GetByteCount(content);
        var safeName = $"{id:N}.txt";

        DockItem item;

        if (bytes <= InlineTextMaxBytes)
        {
            item = new DockItem
            {
                Id = id,
                Type = ItemType.Text,
                FileName = safeName,
                RelativePath = string.Empty,
                TextContent = content,
                Size = bytes,
                ContentType = "text/plain; charset=utf-8",
                Sha256 = ComputeSha256String(content),
                CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };
        }
        else
        {
            var itemDir = Path.Combine(UploadsRoot, id.ToString());
            Directory.CreateDirectory(itemDir);
            var filePath = Path.Combine(itemDir, safeName);
            FileNameSanitizer.EnsureUnderBase(UploadsRoot, filePath);
            File.WriteAllText(filePath, content, System.Text.Encoding.UTF8);

            item = new DockItem
            {
                Id = id,
                Type = ItemType.Text,
                FileName = safeName,
                RelativePath = Path.Combine(id.ToString(), safeName),
                TextFilePath = Path.Combine(id.ToString(), safeName),
                Size = bytes,
                ContentType = "text/plain; charset=utf-8",
                Sha256 = ComputeSha256String(content),
                CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            };
        }

        _db.InsertItem(item);
        Console.WriteLine($"[INFO] Saved text  id={id}  label={safeName}  size={bytes}");
        return item;
    }

    // ── Retrieval ─────────────────────────────────────────────────────────────

    public DockItem? GetItem(Guid id) => _db.GetItem(id);

    public IEnumerable<DockItem> GetAllItems() => _db.GetAllItems();
    public IEnumerable<DockItem> GetPublicItems() => _db.GetPublicItems();

    /// <summary>Returns the text content of a text item (from DB or from file).</summary>
    public string? ReadTextContent(DockItem item)
    {
        if (item.Type != ItemType.Text) return null;
        if (item.TextContent is not null) return item.TextContent;
        if (item.TextFilePath is not null)
        {
            var fullPath = Path.Combine(UploadsRoot, item.TextFilePath);
            if (File.Exists(fullPath))
                return File.ReadAllText(fullPath, System.Text.Encoding.UTF8);
        }
        return null;
    }

    /// <summary>Returns a readable stream for the item (file, download, or text-as-file).</summary>
    public Stream? OpenReadStream(DockItem item)
    {
        if (item.Type == ItemType.File || item.Type == ItemType.Download)
        {
            var path = Path.Combine(UploadsRoot, item.RelativePath);
            return File.Exists(path) ? File.OpenRead(path) : null;
        }
        // Text item
        if (item.TextContent is not null)
            return new MemoryStream(System.Text.Encoding.UTF8.GetBytes(item.TextContent));

        if (item.TextFilePath is not null)
        {
            var path = Path.Combine(UploadsRoot, item.TextFilePath);
            return File.Exists(path) ? File.OpenRead(path) : null;
        }
        return null;
    }

    // ── Mutation ──────────────────────────────────────────────────────────────

    public bool TogglePublic(Guid id, bool isPublic)
    {
        var item = _db.GetItem(id);
        if (item is null) return false;
        item.IsPublic = isPublic;
        _db.UpdateItem(item);
        return true;
    }

    public bool DeleteItem(Guid id)
    {
        var item = _db.GetItem(id);
        if (item is null) return false;

        // Remove files from disk
        if (!string.IsNullOrEmpty(item.RelativePath))
        {
            var itemDir = Path.Combine(UploadsRoot, id.ToString());
            if (Directory.Exists(itemDir))
            {
                try { Directory.Delete(itemDir, recursive: true); }
                catch (Exception ex) { Console.WriteLine($"[WARN] Could not delete directory {itemDir}: {ex.Message}"); }
            }
        }

        _db.DeleteItem(id);
        Console.WriteLine($"[INFO] Deleted item id={id}");
        return true;
    }

    // ── Retention ─────────────────────────────────────────────────────────────

    public void CleanupExpired(int retentionDays, string uploadsRoot)
    {
        var threshold = DateTime.UtcNow.AddDays(-retentionDays);
        var expired = _db.GetItemsOlderThan(threshold).ToList();
        foreach (var item in expired)
        {
            DeleteItem(item.Id);
        }
        if (expired.Count > 0)
            Console.WriteLine($"[INFO] Retention: removed {expired.Count} expired item(s).");
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static string ComputeSha256String(string text)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
