using System.ComponentModel;
using System.Runtime.CompilerServices;
using InspirationManager.Models;

namespace InspirationManager.ViewModels;

/// <summary>列表卡片用的视图模型（只读展示字段）。</summary>
public sealed class ItemVm : INotifyPropertyChanged
{
    public Item Source { get; }

    public ItemVm(Item source)
    {
        Source = source;
    }

    public string Id => Source.Id;
    public string TitleOrUntitled => string.IsNullOrWhiteSpace(Source.Title) ? "（无标题）" : Source.Title;
    public string TypeLabel => Source.Type switch
    {
        ItemType.Inspiration => "灵感",
        ItemType.Plan => "计划",
        ItemType.Solution => "方案",
        ItemType.Project => "项目",
        _ => ""
    };
    public string StarsText => Source.Importance > 0 ? new string('★', Source.Importance) : "";
    public string UpdatedText => FormatRelative(Source.UpdatedAtLocal);
    public string ContentPreview
    {
        get
        {
            var c = (Source.Content ?? "").Replace("\r", "").Replace("\n", " ").Trim();
            return c.Length > 80 ? c[..80] + "…" : c;
        }
    }
    public System.Windows.Visibility PreviewVisibility =>
        string.IsNullOrWhiteSpace(ContentPreview) ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
    public List<string> Tags => Source.Tags;
    public System.Windows.Visibility TagsVisibility =>
        Source.Tags.Count > 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    public static string FormatRelative(DateTime t)
    {
        if (t == DateTime.MinValue) return "";
        var span = DateTime.Now - t;
        if (span.TotalMinutes < 1) return "刚刚";
        if (span.TotalMinutes < 60) return $"{(int)span.TotalMinutes} 分钟前";
        if (span.TotalHours < 24) return $"{(int)span.TotalHours} 小时前";
        if (span.TotalDays < 7) return $"{(int)span.TotalDays} 天前";
        return t.ToString("yyyy-MM-dd");
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
