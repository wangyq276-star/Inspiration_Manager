using System.Text.Json.Serialization;

namespace InspirationManager.Models;

/// <summary>数据文件根结构：与旧版 data.json 兼容（version + items）。</summary>
public sealed class AppData
{
    [JsonPropertyName("version")]
    public int Version { get; set; } = 1;

    [JsonPropertyName("items")]
    public List<Item> Items { get; set; } = new();
}

/// <summary>加载数据时返回的异常提示，交由界面显示。</summary>
public sealed class DataNotice
{
    public string Kind { get; init; } = "";      // corrupt | repaired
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
