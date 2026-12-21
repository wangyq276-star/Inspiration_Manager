using System.ComponentModel;
using System.Windows;
using InspirationManager.Models;
using InspirationManager.Services;

namespace InspirationManager.ViewModels;

public sealed class ItemVm : INotifyPropertyChanged
{
    public Item Source { get; }

    public ItemVm(Item source) => Source = source;

    public string Id => Source.Id;
    public string TitleOrUntitled => string.IsNullOrWhiteSpace(Source.Title) ? "（无标题）" : Source.Title;
    public string TypeLabel => Source.Type.Label();
    public string StarsText => Source.Importance > 0 ? new string('★', Source.Importance) : "";
    public string UpdatedText => FormatRelative(Source.UpdatedAtLocal);
    public string ContentPreview => Preview(MarkdownRenderer.StripMarkdown(Source.Content));
    public Visibility PreviewVisibility => string.IsNullOrWhiteSpace(ContentPreview) ? Visibility.Collapsed : Visibility.Visible;
    public List<string> Tags => Source.Tags;
    public Visibility TagsVisibility => Source.Tags.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string ReviewTagsText => Source.Tags.Count == 0 ? "" : "#" + Source.Tags[0] + (Source.Tags.Count > 1 ? $" +{Source.Tags.Count - 1}" : "");
    public Visibility ReviewTagsVisibility => Source.Tags.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string TrashedText => DateTime.TryParse(Source.TrashedAt, out var d) ? $"删除于 {d.ToLocalTime():yyyy-MM-dd HH:mm}" : "";

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    public static string Preview(string? raw)
    {
        var c = (raw ?? "").Replace("\r", "").Replace("\n", " ").Trim();
        return c.Length > 80 ? c[..80] + "…" : c;
    }

    public static string FormatRelative(DateTime t)
    {
        if (t == DateTime.MinValue) return "";
        var span = DateTime.Now - t;
        return span.TotalMinutes < 1 ? "刚刚"
            : span.TotalMinutes < 60 ? $"{(int)span.TotalMinutes} 分钟前"
            : span.TotalHours < 24 ? $"{(int)span.TotalHours} 小时前"
            : span.TotalDays < 7 ? $"{(int)span.TotalDays} 天前"
            : t.ToString("yyyy-MM-dd");
    }
}
