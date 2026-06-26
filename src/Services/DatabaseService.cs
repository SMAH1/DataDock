using DataDock.Models;
using DataDock.Serialization;
using EmbedDB;

namespace DataDock.Services;

public sealed class DatabaseService : IDisposable
{
    private EmbedDatabase _db = null!;

    public DatabaseService(string path)
    {
        path = Path.GetFullPath(path);

        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        _db = new EmbedDatabase(path);

        _db
            .Register(AppJsonContext.Default.DockItem)
            .Register(AppJsonContext.Default.CfgItem);

        _db.Initialize(); // Loads data from disk into memory
    }

    public IEmbedDBCollection<DockItem> Items => _db.GetCollection<DockItem>();
    public IEmbedDBCollection<CfgItem> Settings => _db.GetCollection<CfgItem>();

    // ── Settings helpers ──────────────────────────────────────────────────────

    public string? GetSetting(string key)
    {
        var doc = Settings.Query.Where(a => a.Key == key).FirstOrDefault();
        return doc?.Value;
    }

    public void SetSetting(string key, string value)
    {
        var doc = Settings.Query.Where(a => a.Key == key).FirstOrDefault();
        if (doc is not null)
            Settings.Update(
                match: u => u.Key == key,
                mutator: u => u.Value = value
            );
        else
            Settings.Add(new CfgItem { Key = key, Value = value });
    }

    public void DeleteSetting(string key)
    {
        Settings.Delete(p => p.Key == key);
    }

    public IReadOnlyDictionary<string, string> GetAllSettings()
    {
        return Settings.Query.ToDictionary(item => item.Key, item => item.Value);
    }

    // ── Item CRUD ─────────────────────────────────────────────────────────────

    public void InsertItem(DockItem item)
    {
        Items.Add(item);
    }

    public DockItem? GetItem(Guid id)
    {
        return Items.Query.Where(a => a.Id == id).FirstOrDefault();
    }

    public bool DeleteItem(Guid id)
    {
        return Items.Delete(p => p.Id == id) > 0;
    }

    public void UpdateItem(DockItem item)
    {
        Items.Update(
            match: u => u.Id == item.Id,
            mutator: u =>
            {
                u.Type = item.Type;
                u.FileName = item.FileName;
                u.RelativePath = item.RelativePath;
                u.TextContent = item.TextContent;
                u.TextFilePath = item.TextFilePath;
                u.SourceUrl = item.SourceUrl;
                u.Size = item.Size;
                u.ContentType = item.ContentType;
                u.IsPublic = item.IsPublic;
                u.Sha256 = item.Sha256;
            }
        );
    }

    public IEnumerable<DockItem> GetAllItems()
    {
        return Items.Query;
    }

    public IEnumerable<DockItem> GetPublicItems()
    {
        return Items.Query.Where(x => x.IsPublic).ToList();
    }

    public IEnumerable<DockItem> GetItemsOlderThan(DateTime threshold)
    {
        return Items.Query.Where(x => x.CreatedAt < new DateTimeOffset(threshold).ToUnixTimeSeconds()).ToList();
    }

    public void Dispose() => _db?.Dispose();
}
