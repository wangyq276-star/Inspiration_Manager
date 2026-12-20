using System.Windows;
using System.Windows.Controls;
using InspirationManager.Models;
using InspirationManager.Services;

namespace InspirationManager.Views;

public partial class BinWindow : Window
{
    private readonly Store _store;
    private readonly AppData _data;

    public BinWindow(Store store, AppData data)
    {
        InitializeComponent();
        _store = store;
        _data = data;
        Refresh();
    }

    private void Refresh()
    {
        var list = _data.Items
            .Where(i => i.IsTrashed)
            .OrderByDescending(i => i.TrashedAt)
            .Select(i => new BinRow(i))
            .ToList();
        BinList.ItemsSource = list;
        EmptyText.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnRestore_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not string id) return;
        try { _store.RestoreItem(_data, id); }
        catch (Exception ex) { ShowError(ex); return; }
        Refresh();
    }

    private void BtnPurge_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not string id) return;
        var item = _data.Items.FirstOrDefault(i => i.Id == id);
        if (item == null) return;
        var name = string.IsNullOrWhiteSpace(item.Title) ? "（无标题）" : item.Title;
        if (MessageBox.Show($"确定要彻底删除「{name}」吗？\n彻底删除后无法恢复！", "灵感管理",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        if (MessageBox.Show("再次确认：真的要永久删除这条内容吗？此操作不可撤销。", "灵感管理",
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        try { _store.PurgeItem(_data, id); }
        catch (Exception ex) { ShowError(ex); return; }
        Refresh();
    }

    private void ShowError(Exception ex) =>
        MessageBox.Show($"操作失败：{ex.Message}", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Warning);

    private sealed class BinRow
    {
        private readonly Item _item;
        public BinRow(Item item) { _item = item; }
        public string Id => _item.Id;
        public string TitleOrUntitled => string.IsNullOrWhiteSpace(_item.Title) ? "（无标题）" : _item.Title;
        public string TypeLabel => _item.Type switch
        {
            ItemType.Inspiration => "灵感",
            ItemType.Plan => "计划",
            ItemType.Solution => "方案",
            ItemType.Project => "项目",
            _ => ""
        };
        public string ContentPreview
        {
            get
            {
                var c = (_item.Content ?? "").Replace("\r", "").Replace("\n", " ").Trim();
                return c.Length > 80 ? c[..80] + "…" : c;
            }
        }
        public string TrashedText => DateTime.TryParse(_item.TrashedAt, out var d)
            ? $"删除于 {d.ToLocalTime():yyyy-MM-dd HH:mm}"
            : "";
    }
}
