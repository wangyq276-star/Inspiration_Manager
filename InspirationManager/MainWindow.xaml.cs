using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using InspirationManager.Models;
using InspirationManager.Services;
using InspirationManager.ViewModels;
using Microsoft.Win32;

namespace InspirationManager;

public partial class MainWindow : Window
{
    private readonly Store _store = new();
    private AppData _data = new();
    private DataNotice? _notice;

    private string? _selectedId;
    private bool _binMode;
    private string _filter = "all";          // all | inspiration | plan | solution | project | tag:<name>
    private string _search = "";
    private bool _suppressEvents;

    // 详情编辑器状态
    private Item? _editing;
    private bool _draftDirty;
    private DispatcherTimer _saveTimer;
    private DispatcherTimer _toastTimer;

    private static readonly (ItemType Type, string Label)[] TypeChoices =
    {
        (ItemType.Inspiration, "灵感"),
        (ItemType.Plan, "计划"),
        (ItemType.Solution, "方案"),
        (ItemType.Project, "项目")
    };

    private static string TypeLabel(ItemType type) => type switch
    {
        ItemType.Inspiration => "灵感",
        ItemType.Plan => "计划",
        ItemType.Solution => "方案",
        ItemType.Project => "项目",
        _ => ""
    };

    public MainWindow()
    {
        InitializeComponent();
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); CommitDraft(); };
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); SaveStatus.Text = _draftDirty ? "编辑中…" : ""; };

        TypeBox.ItemsSource = TypeChoices.Select(t => t.Label).ToList();
        SearchBox.GotKeyboardFocus += (_, _) => SearchPlaceholder.Visibility = Visibility.Collapsed;
        SearchBox.LostKeyboardFocus += (_, _) =>
            SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnWindowClosing;

        LoadAll();
    }

    // ================= 数据加载与视图刷新 =================

    private void LoadAll()
    {
        var result = _store.Load();
        _data = result.Data;
        _notice = result.Notice;
        RenderNotice();
        RefreshAll();
    }

    private void RefreshAll()
    {
        RefreshNavCounts();
        RefreshList();
        RefreshDetail();
    }

    private IEnumerable<Item> VisibleItems => _data.Items.Where(i => !i.IsTrashed);

    private void RefreshNavCounts()
    {
        var visible = VisibleItems.ToList();
        NavAllCount.Text = visible.Count.ToString();
        NavInspirationCount.Text = visible.Count(i => i.Type == ItemType.Inspiration).ToString();
        NavPlanCount.Text = visible.Count(i => i.Type == ItemType.Plan).ToString();
        NavSolutionCount.Text = visible.Count(i => i.Type == ItemType.Solution).ToString();
        NavProjectCount.Text = visible.Count(i => i.Type == ItemType.Project).ToString();
        BtnBin.Content = $"回收站（{_data.Items.Count(i => i.IsTrashed)}）";

        // 标签导航
        _suppressEvents = true;
        TagNavList.Items.Clear();
        var tags = visible.SelectMany(i => i.Tags).Distinct().OrderBy(t => t).ToList();
        if (tags.Count == 0)
        {
            TagNavList.Items.Add(new ListBoxItem
            {
                Content = new TextBlock { Text = "暂无标签", FontSize = 12, Foreground = (Brush)FindResource("MutedBrush") },
                IsEnabled = false,
                Tag = ""
            });
        }
        foreach (var tag in tags)
        {
            var count = visible.Count(i => i.Tags.Contains(tag));
            var sp = new DockPanel();
            sp.Children.Add(new TextBlock { Text = tag, FontSize = 13 });
            var cnt = new TextBlock { Text = count.ToString(), FontSize = 12, Foreground = (Brush)FindResource("MutedBrush") };
            DockPanel.SetDock(cnt, Dock.Right);
            sp.Children.Insert(0, cnt);
            var row = new ListBoxItem { Content = sp, Tag = "tag:" + tag };
            TagNavList.Items.Add(row);
            if (_filter == "tag:" + tag) TagNavList.SelectedItem = row;
        }
        _suppressEvents = false;
    }

    private IEnumerable<Item> FilteredItems()
    {
        var q = _search.Trim();
        return VisibleItems
            .Where(i =>
            {
                if (_filter.StartsWith("tag:")) return i.Tags.Contains(_filter[4..]);
                if (_filter != "all") return i.Type.ToString().ToLowerInvariant() == _filter;
                return true;
            })
            .Where(i => q.Length == 0
                        || i.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || i.Content.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i => i.UpdatedAtLocal)
            .ToList();
    }

    private void RefreshList()
    {
        var items = FilteredItems().ToList();
        _suppressEvents = true;
        ItemList.ItemsSource = items.Select(i => new ItemVm(i)).ToList();
        ItemList.SelectedItem = ItemList.Items.Cast<ItemVm>().FirstOrDefault(v => v.Id == _selectedId);
        _suppressEvents = false;

        ListEmpty.Visibility = items.Count == 0 && !_binMode ? Visibility.Visible : Visibility.Collapsed;
        ListEmpty.Text = _search.Trim().Length > 0 || _filter != "all" ? "没有符合条件的条目" : "还没有条目，点「＋ 新建灵感」开始";
        ListCount.Text = $"{items.Count} 条";
    }

    // ================= 导航与筛选 =================

    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || NavList.SelectedItem is not ListBoxItem li) return;
        _binMode = false;
        _suppressEvents = true;
        TagNavList.SelectedItem = null;
        _suppressEvents = false;
        _filter = li.Tag?.ToString() ?? "all";
        ListTitle.Text = _filter switch
        {
            "inspiration" => "灵感",
            "plan" => "计划",
            "solution" => "方案",
            "project" => "项目",
            _ => "全部条目"
        };
        RefreshList();
    }

    private void TagNavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || TagNavList.SelectedItem is not ListBoxItem li || li.Tag?.ToString() is not { Length: > 4 } tag) return;
        _binMode = false;
        _suppressEvents = true;
        NavList.SelectedItem = null;
        _suppressEvents = false;
        _filter = tag;
        ListTitle.Text = "标签 · " + tag[4..];
        RefreshList();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _search = SearchBox.Text;
        SearchPlaceholder.Visibility = _search.Length == 0 && !SearchBox.IsKeyboardFocused
            ? Visibility.Visible : Visibility.Collapsed;
        RefreshList();
    }

    // ================= 列表选择 =================

    private void ItemList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || ItemList.SelectedItem is not ItemVm vm) return;
        SelectItem(vm.Id);
    }

    private void SelectItem(string? id)
    {
        if (id == _selectedId) return;
        if (!EnsureDraftCommitted()) return;
        _selectedId = id;
        RefreshDetail();
        _suppressEvents = true;
        ItemList.SelectedItem = ItemList.Items.Cast<ItemVm>().FirstOrDefault(v => v.Id == id);
        _suppressEvents = false;
    }

    // ================= 详情编辑 =================

    private void RefreshDetail()
    {
        var item = _selectedId == null ? null : _data.Items.FirstOrDefault(i => i.Id == _selectedId && !i.IsTrashed);
        if (item == null)
        {
            _editing = null;
            _draftDirty = false;
            EditorRoot.Visibility = Visibility.Collapsed;
            EmptyState.Visibility = Visibility.Visible;
            return;
        }

        EditorRoot.Visibility = Visibility.Visible;
        EmptyState.Visibility = Visibility.Collapsed;

        // 切换了条目：重置草稿与输入框
        if (_editing?.Id != item.Id)
        {
            _saveTimer.Stop();
            _editing = item.DeepClone();
            _draftDirty = false;
            _suppressEvents = true;
            TitleBox.Text = item.Title;
            ContentBox.Text = item.Content;
            TypeBox.SelectedIndex = (int)item.Type;
            _suppressEvents = false;
            SaveStatus.Text = "";
        }

        MetaText.Text = $"创建于 {item.CreatedAtLocal:yyyy-MM-dd HH:mm}" +
                        (item.UpdatedAt != item.CreatedAt ? $"  ·  更新于 {item.UpdatedAtLocal:yyyy-MM-dd HH:mm}" : "");
        RenderBreadcrumb(item);
        RenderStars(item);
        RenderTags(item);
        RenderChildren(item);
        UpdateDeriveMenu(item);
    }

    private void RenderBreadcrumb(Item item)
    {
        var parts = new List<string>();
        var cur = item.ParentId == null ? null : _data.Items.FirstOrDefault(i => i.Id == item.ParentId);
        var guard = 0;
        while (cur != null && guard++ < 20)
        {
            parts.Insert(0, string.IsNullOrWhiteSpace(cur.Title) ? "（无标题）" : cur.Title);
            cur = cur.ParentId == null ? null : _data.Items.FirstOrDefault(i => i.Id == cur.ParentId);
        }
        if (parts.Count > 0)
        {
            Breadcrumb.Text = "上级：" + string.Join("  ›  ", parts);
            Breadcrumb.Visibility = Visibility.Visible;
        }
        else
        {
            Breadcrumb.Visibility = Visibility.Collapsed;
        }
    }

    private void RenderStars(Item item)
    {
        StarsPanel.Children.Clear();
        for (int n = 1; n <= 5; n++)
        {
            var star = new TextBlock
            {
                Text = "★",
                FontSize = 19,
                Margin = new Thickness(0, 0, 3, 0),
                Cursor = Cursors.Hand,
                Foreground = n <= item.Importance
                    ? (Brush)FindResource("GoldBrush")
                    : new SolidColorBrush(Color.FromRgb(0xDD, 0xD6, 0xCA))
            };
            int value = n;
            star.MouseLeftButtonUp += (_, _) =>
            {
                if (!EnsureDraftCommitted()) return;
                var target = _data.Items.FirstOrDefault(i => i.Id == item.Id);
                if (target == null) return;
                target.Importance = target.Importance == value ? 0 : value;
                try { _store.Persist(_data); } catch (Exception ex) { ShowError(ex); return; }
                _editing = target.DeepClone();
                RenderStars(target);
                RefreshList();
            };
            StarsPanel.Children.Add(star);
        }
    }

    private void RenderTags(Item item)
    {
        TagList.Items.Clear();
        foreach (var tag in item.Tags)
        {
            var chip = new Border
            {
                Background = (Brush)FindResource("AccentSoftBrush"),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 3, 6, 3),
                Margin = new Thickness(0, 0, 6, 5)
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = tag, FontSize = 12, Foreground = (Brush)FindResource("AccentBrush") });
            var x = new TextBlock
            {
                Text = "×",
                FontSize = 12,
                Margin = new Thickness(6, 0, 0, 0),
                Foreground = (Brush)FindResource("MutedBrush"),
                Cursor = Cursors.Hand,
                ToolTip = "移除标签"
            };
            x.MouseLeftButtonUp += (_, _) => RemoveTag(item.Id, tag);
            sp.Children.Add(x);
            chip.Child = sp;
            TagList.Items.Add(chip);
        }
    }

    private void RenderChildren(Item item)
    {
        ChildrenPanel.Children.Clear();
        var kids = _data.Items.Where(i => i.ParentId == item.Id && !i.IsTrashed).OrderBy(i => i.CreatedAtLocal).ToList();
        if (kids.Count == 0)
        {
            ChildrenPanel.Visibility = Visibility.Collapsed;
            return;
        }
        ChildrenPanel.Visibility = Visibility.Visible;
        ChildrenPanel.Children.Add(new TextBlock
        {
            Text = $"下级条目（{kids.Count}）",
            FontSize = 12,
            Foreground = (Brush)FindResource("MutedBrush"),
            Margin = new Thickness(0, 0, 0, 8)
        });
        foreach (var kid in kids)
        {
            var btn = new Button
            {
                Style = (Style)FindResource("GhostButton"),
                HorizontalAlignment = HorizontalAlignment.Left,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(10, 6, 12, 6),
                Content = $"{TypeLabel(kid.Type)} · {(string.IsNullOrWhiteSpace(kid.Title) ? "（无标题）" : kid.Title)}"
            };
            var kidId = kid.Id;
            btn.Click += (_, _) => SelectItem(kidId);
            ChildrenPanel.Children.Add(btn);
        }
    }

    private void UpdateDeriveMenu(Item item)
    {
        BtnDerive.Visibility = item.Type == ItemType.Project ? Visibility.Collapsed : Visibility.Visible;
        var menu = new ContextMenu();
        for (var t = item.Type + 1; t <= ItemType.Project; t++)
        {
            var target = t;
            var mi = new MenuItem { Header = $"派生为{TypeLabel(target)}" };
            mi.Click += (_, _) => Derive(item.Id, target);
            menu.Items.Add(mi);
        }
        BtnDerive.ContextMenu = menu;
        BtnDerive.Click -= BtnDerive_Click;
        BtnDerive.Click += BtnDerive_Click;
    }

    private void BtnDerive_Click(object sender, RoutedEventArgs e)
    {
        if (BtnDerive.ContextMenu != null)
        {
            BtnDerive.ContextMenu.PlacementTarget = BtnDerive;
            BtnDerive.ContextMenu.IsOpen = true;
        }
    }

    private void Derive(string parentId, ItemType type)
    {
        if (!EnsureDraftCommitted()) return;
        var parent = _data.Items.FirstOrDefault(i => i.Id == parentId);
        if (parent == null) return;
        try
        {
            var child = _store.SaveItem(_data, new Item { Type = type, ParentId = parent.Id });
            _selectedId = child.Id;
            _editing = null;
            RefreshAll();
            TitleBox.Focus();
        }
        catch (Exception ex) { ShowError(ex); }
    }

    // ================= 草稿与自动保存 =================

    private void TitleBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEvents || _editing == null) return;
        _editing.Title = TitleBox.Text;
        MarkDirty();
    }

    private void ContentBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEvents || _editing == null) return;
        _editing.Content = ContentBox.Text;
        MarkDirty();
    }

    private void TypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || _editing == null || TypeBox.SelectedIndex < 0) return;
        var newType = (ItemType)TypeBox.SelectedIndex;
        if (newType == _editing.Type) return;
        _editing.Type = newType;
        var ok = CommitDraft();
        if (!ok)
        {
            _suppressEvents = true;
            TypeBox.SelectedIndex = (int)(_data.Items.First(i => i.Id == _editing.Id).Type);
            _suppressEvents = false;
        }
    }

    private void MarkDirty()
    {
        _draftDirty = true;
        SaveStatus.Text = "编辑中…";
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>把草稿落盘；返回 false 表示保存失败且用户选择不继续。</summary>
    private bool CommitDraft()
    {
        _saveTimer.Stop();
        if (!_draftDirty || _editing == null) return true;

        try
        {
            SaveStatus.Text = "保存中…";
            var saved = _store.SaveItem(_data, _editing);
            _editing = saved.DeepClone();
            _draftDirty = false;
            SaveStatus.Text = "已保存";
            _toastTimer.Stop();
            _toastTimer.Start();
            RefreshNavCounts();
            RefreshList();
            UpdateDetailMeta(saved);
            return true;
        }
        catch (Exception ex)
        {
            SaveStatus.Text = "保存失败";
            return MessageBox.Show($"保存失败：{ex.Message}\n\n继续操作将丢失未保存的修改。仍要继续吗？", "灵感管理",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }
    }

    private void UpdateDetailMeta(Item item)
    {
        MetaText.Text = $"创建于 {item.CreatedAtLocal:yyyy-MM-dd HH:mm}" +
                        (item.UpdatedAt != item.CreatedAt ? $"  ·  更新于 {item.UpdatedAtLocal:yyyy-MM-dd HH:mm}" : "");
    }

    private bool EnsureDraftCommitted() => CommitDraft();

    private void BtnTrash_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null) return;
        var item = _data.Items.FirstOrDefault(i => i.Id == _editing.Id);
        if (item == null) return;
        if (MessageBox.Show($"确定要删除「{(string.IsNullOrWhiteSpace(item.Title) ? "（无标题）" : item.Title)}」吗？\n删除后可在左侧「回收站」中找回。",
                "灵感管理", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        try
        {
            _store.TrashItem(_data, item.Id);
        }
        catch (Exception ex) { ShowError(ex); return; }
        _saveTimer.Stop();
        _draftDirty = false;
        _editing = null;
        _selectedId = null;
        RefreshAll();
    }

    // ================= 标签 =================

    private void BtnAddTag_Click(object sender, RoutedEventArgs e) => AddTagFromInput();

    private void TagInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            AddTagFromInput();
        }
    }

    private void AddTagFromInput()
    {
        if (_editing == null) return;
        var val = TagInput.Text.Trim();
        if (val.Length == 0) return;
        if (val.Length > Store.MaxTagLen)
        {
            MessageBox.Show($"标签过长（最多 {Store.MaxTagLen} 个字符）", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_editing.Tags.Contains(val))
        {
            TagInput.Text = "";
            return;
        }
        if (_editing.Tags.Count >= Store.MaxTags)
        {
            MessageBox.Show($"标签过多（最多 {Store.MaxTags} 个）", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _editing.Tags.Add(val);
        TagInput.Text = "";
        var ok = CommitDraft();
        if (ok) RenderTags(_editing);
    }

    private void RemoveTag(string itemId, string tag)
    {
        if (_editing == null) return;
        if (!EnsureDraftCommitted()) return;
        _editing.Tags.Remove(tag);
        var ok = CommitDraft();
        if (ok) RenderTags(_editing);
    }

    // ================= 新建 =================

    private void BtnNew_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureDraftCommitted()) return;
        try
        {
            var item = _store.SaveItem(_data, new Item { Type = ItemType.Inspiration });
            _binMode = false;
            _filter = "all";
            _search = "";
            _suppressEvents = true;
            SearchBox.Text = "";
            NavList.SelectedItem = NavAll;
            _suppressEvents = false;
            ListTitle.Text = "全部条目";
            _selectedId = item.Id;
            _editing = null;
            RefreshAll();
            TitleBox.Focus();
        }
        catch (Exception ex) { ShowError(ex); }
    }

    // ================= 回收站与数据操作 =================

    private void BtnBin_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureDraftCommitted()) return;
        OpenBinWindow();
    }

    private void OpenBinWindow()
    {
        var win = new Views.BinWindow(_store, _data) { Owner = this };
        win.ShowDialog();
        // 回收站窗口关闭后重新加载数据
        LoadAll();
    }

    private void BtnDataFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_store.UserDataDir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.UserDataDir}\"") { UseShellExecute = true });
    }

    private void BtnBackups_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureDraftCommitted()) return;
        var win = new Views.BackupWindow(_store) { Owner = this };
        if (win.ShowDialog() == true) LoadAll();
    }

    private void BtnExport_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureDraftCommitted()) return;
        var dlg = new SaveFileDialog
        {
            Title = "导出数据",
            FileName = $"灵感管理-导出-{Store.TimestampNow()}.json",
            Filter = "JSON 文件 (*.json)|*.json"
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            _store.ExportTo(dlg.FileName, _data);
            MessageBox.Show($"数据已导出到：\n{dlg.FileName}", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { ShowError(ex); }
    }

    // ================= 提示与异常 =================

    private void RenderNotice()
    {
        if (_notice == null)
        {
            NoticeBar.Visibility = Visibility.Collapsed;
            return;
        }
        NoticeBar.Visibility = Visibility.Visible;
        NoticeText.Text = _notice.Message;
        BtnNoticeRestore.Visibility = _notice.Kind == "corrupt" ? Visibility.Visible : Visibility.Collapsed;
        NoticeBar.Background = _notice.Kind == "corrupt"
            ? new SolidColorBrush(Color.FromRgb(0xF7, 0xE7, 0xE4))
            : new SolidColorBrush(Color.FromRgb(0xFF, 0xF6, 0xDC));
    }

    private void BtnNoticeDismiss_Click(object sender, RoutedEventArgs e)
    {
        _notice = null;
        RenderNotice();
    }

    private void BtnNoticeRestore_Click(object sender, RoutedEventArgs e)
    {
        var win = new Views.BackupWindow(_store) { Owner = this };
        if (win.ShowDialog() == true) LoadAll();
    }

    private void ShowError(Exception ex)
    {
        MessageBox.Show($"操作失败：{ex.Message}", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // ================= 窗口事件与快捷键 =================

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mod = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (mod && e.Key == Key.S)
        {
            e.Handled = true;
            CommitDraft();
        }
        else if (mod && e.Key == Key.F)
        {
            e.Handled = true;
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
        else if (mod && e.Key == Key.N)
        {
            e.Handled = true;
            BtnNew_Click(sender, e);
        }
        else if (e.Key == Key.Escape)
        {
            if (BtnDerive.ContextMenu?.IsOpen == true) BtnDerive.ContextMenu.IsOpen = false;
        }
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!CommitDraft()) e.Cancel = true;
    }
}
