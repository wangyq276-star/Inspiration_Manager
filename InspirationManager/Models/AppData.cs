using System.Text.Json.Serialization;

namespace InspirationManager.Models;

public sealed class AppData
{
    [JsonPropertyName("version")] public int Version { get; set; } = 1;
    [JsonPropertyName("items")] public List<Item> Items { get; set; } = new();
}

public sealed class DataNotice
{
    public string Kind { get; init; } = "";
    public string Message { get; init; } = "";
    public string? CorruptFile { get; init; }
    public string? LatestBackup { get; init; }
}

public sealed class LoadResult
{
    public AppData Data { get; init; } = new();
    public DataNotice? Notice { get; init; }
}

public sealed class BackupEntry
{
    public string Name { get; init; } = "";
    public long Size { get; init; }
    public DateTime LocalTime { get; init; }
    public string Display => LocalTime.ToString("yyyy-MM-dd HH:mm:ss");
    public string SizeText => $"{Math.Max(1, Size / 1024)} KB";
}
