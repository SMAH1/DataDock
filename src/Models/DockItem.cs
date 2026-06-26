using System.Text.Json.Serialization;

namespace DataDock.Models;

[JsonConverter(typeof(JsonStringEnumConverter<ItemType>))]
public enum ItemType { File, Text, Download }

/// <summary>Represents a stored item (file or text) in DataDock.</summary>
public sealed class DockItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ItemType Type { get; set; }

    /// <summary>Display name / original file name.</summary>
    public string FileName { get; set; } = string.Empty;

    /// <summary>Path relative to the uploads root, e.g. "abc-guid/report.pdf".</summary>
    public string RelativePath { get; set; } = string.Empty;

    /// <summary>Inline text content for short texts (≤ 4 KB).</summary>
    public string? TextContent { get; set; }

    /// <summary>Relative path to text file for long texts (> 4 KB).</summary>
    public string? TextFilePath { get; set; }

    /// <summary>Original URL for items fetched via URL download.</summary>
    public string? SourceUrl { get; set; }

    public long Size { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public long CreatedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    public bool IsPublic { get; set; }
    public string? Sha256 { get; set; }
}
