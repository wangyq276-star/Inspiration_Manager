using System.Text.Json.Serialization;

namespace InspirationManager.Models;

/// <summary>条目类型：灵感 → 计划 → 方案 → 项目，索引越大层级越深。</summary>
public enum ItemType
{
    Inspiration = 0,
    Plan = 1,
    Solution = 2,
    Project = 3
}

/// <summary>单个条目。字段名与旧版 Electron 的 data.json 保持一致，直接兼容。</summary>
public sealed class Item
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [JsonPropertyName("type")]
    public ItemType Type { get; set; } = ItemType.Inspiration;

    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("content")]
    public string Content { get; set; } = "";

    [JsonPropertyName("importance")]
    public int Importance { get; set; }

    [JsonPropertyName("parentId")]
    public string? ParentId { get; set; }

    [JsonPropertyName("tags")]
    public List<string> Tags { get; set; } = new();

    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = "";

    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = "";

    [JsonPropertyName("trashedAt")]
    public string? TrashedAt { get; set; }

    [JsonIgnore]
    public bool IsTrashed => !string.IsNullOrEmpty(TrashedAt);

    [JsonIgnore]
    public DateTime CreatedAtLocal => DateTime.TryParse(CreatedAt, out var d) ? d.ToLocalTime() : DateTime.MinValue;
    [JsonIgnore]
    public DateTime UpdatedAtLocal => DateTime.TryParse(UpdatedAt, out var d) ? d.ToLocalTime() : DateTime.MinValue;

    public Item DeepClone() => new()
    {
        Id = Id,
        Type = Type,
        Title = Title,
        Content = Content,
        Importance = Importance,
        ParentId = ParentId,
        Tags = new List<string>(Tags),
        CreatedAt = CreatedAt,
        UpdatedAt = UpdatedAt,
        TrashedAt = TrashedAt
    };
}
