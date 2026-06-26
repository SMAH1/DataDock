using DataDock.Models;
using System.Text.Json.Serialization;

namespace DataDock.Serialization;

// ── DTOs ─────────────────────────────────────────────────────────────────────

public record ItemDto(
    string Id,
    string Type,
    string Name,
    long Size,
    string ContentType,
    long CreatedAt,
    bool IsPublic,
    string? Sha256);

public record SessionDto(
    bool IsAuthenticated,
    string SecurityMode,
    string Version);

public record AuthRequest(string Code);

public record TextRequest(string Content);

public record UrlRequest(string Url);

public record TogglePublicRequest(bool IsPublic);

public record ApiResult(bool Success, string? Message);

public record HealthResponse(string Status, string Version);

public record LocaleEntry(string Code, string Name);

public record ConfigEntry(
    string Key,
    string Value,
    string Label,
    string Description,
    string Type,
    string Default,
    string[] Options);

public record ConfigUpdateRequest(string? Value);

// ── JSON source-generation context ───────────────────────────────────────────

[JsonSerializable(typeof(LocaleEntry[]))]
[JsonSerializable(typeof(ItemDto))]
[JsonSerializable(typeof(ItemDto[]))]
[JsonSerializable(typeof(List<ItemDto>))]
[JsonSerializable(typeof(CfgItem))]
[JsonSerializable(typeof(DockItem))]
[JsonSerializable(typeof(DockItem[]))]
[JsonSerializable(typeof(SessionDto))]
[JsonSerializable(typeof(AuthRequest))]
[JsonSerializable(typeof(TextRequest))]
[JsonSerializable(typeof(UrlRequest))]
[JsonSerializable(typeof(TogglePublicRequest))]
[JsonSerializable(typeof(ApiResult))]
[JsonSerializable(typeof(HealthResponse))]
[JsonSerializable(typeof(ConfigEntry))]
[JsonSerializable(typeof(ConfigEntry[]))]
[JsonSerializable(typeof(ConfigUpdateRequest))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal partial class AppJsonContext : JsonSerializerContext { }
