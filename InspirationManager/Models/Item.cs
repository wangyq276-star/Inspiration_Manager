using System.Text.Json.Serialization;

namespace InspirationManager.Models;

public enum ItemType { Inspiration = 0, Plan = 1, Solution = 2, Project = 3 }

public static class ItemTypeExtensions
{
    private static readonly string[] Labels = { "灵感", "计划", "方案", "项目" };
    public static string Label(this ItemType type) => (int)type is >= 0 and < 4 ? Labels[(int)type] : "";
}

public sealed class Item
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString();
    [JsonPropertyName("type")] public ItemType Type { get; set; } = ItemType.Inspiration;
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("content")] public string Content { get; set; } = "";
    [JsonPropertyName("importance")] public int Importance { get; set; }
    [JsonPropertyName("parentId")] public string? ParentId { get; set; }
    [JsonPropertyName("tags")] public List<string> Tags { get; set; } = new();
    [JsonPropertyName("createdAt")] public string CreatedAt { get; set; } = "";
    [JsonPropertyName("updatedAt")] public string UpdatedAt { get; set; } = "";
    [JsonPropertyName("trashedAt")] public string? TrashedAt { get; set; }

    [JsonIgnore] public bool IsTrashed => !string.IsNullOrEmpty(TrashedAt);
    [JsonIgnore] public DateTime CreatedAtLocal => Local(CreatedAt);
    [JsonIgnore] public DateTime UpdatedAtLocal => Local(UpdatedAt);
    private static DateTime Local(string s) => DateTime.TryParse(s, out var d) ? d.ToLocalTime() : DateTime.MinValue;

    public Item DeepClone()
    {
        var copy = (Item)MemberwiseClone();
        copy.Tags = new List<string>(Tags);
        return copy;
    }
}
