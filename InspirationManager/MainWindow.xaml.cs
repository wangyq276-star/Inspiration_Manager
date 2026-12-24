using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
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
    private readonly Dictionary<string, ItemVm> _vms = new();
    private readonly TextBlock[] _stars = new TextBlock[5];
    private DataNotice? _notice;
    private string? _selectedId;
    private string _filter = "all";
    private string _search = "";
    private bool _suppressEvents;
    private Item? _editing;
    private bool _draftDirty;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _searchTimer;
    private ItemType? _deriveType;
    private bool _markdownPreview;
    private DateOnly _reviewDay;
    private string _lastTagKey = "";
    private readonly Dictionary<string, TextBlock> _tagCountTexts = new();
    private static readonly Brush EmptyStarBrush = new SolidColorBrush(Color.FromRgb(0xDD, 0xD6, 0xCA));

    private static readonly string[] TypeLabels = Enum.GetValues<ItemType>().Select(t => t.Label()).ToArray();

    public MainWindow()
    {
        InitializeComponent();
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); CommitDraft(); };
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); SaveStatus.Text = _draftDirty ? "编辑中…" : ""; };
        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); _search = SearchBox.Text; RefreshList(); };

        TypeBox.ItemsSource = TypeLabels;
        SearchBox.GotKeyboardFocus += (_, _) => SearchPlaceholder.Visibility = Visibility.Collapsed;
        SearchBox.LostKeyboardFocus += (_, _) => SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        for (int n = 1; n <= 5; n++)
        {
            int value = n;
            var star = new TextBlock { Text = "★", FontSize = 19, Margin = new Thickness(0, 0, 3, 0), Cursor = Cursors.Hand };
            star.MouseLeftButtonUp += (_, _) => SetImportance(_editing, value);
            _stars[n - 1] = star;
            StarsPanel.Children.Add(star);
        }
        PreviewKeyDown += OnPreviewKeyDown;
        Closing += OnWindowClosing;
        Activated += (_, _) =>
        {
            if (DateOnly.FromDateTime(DateTime.Now) != _reviewDay) RefreshDailyReview();
        };
        LoadAll();
    }

    private void LoadAll()
    {
        var result = _store.Load();
        _data = result.Data;
        _notice = result.Notice;
        _vms.Clear();
        RenderNotice();
        RefreshAll();
    }

    private void RefreshAll()
    {
        RefreshNavCounts();
        RefreshDailyReview();
        RefreshList();
        RefreshDetail();
    }

    private void RefreshDailyReview()
    {
        var day = DateOnly.FromDateTime(DateTime.Now);
        var visible = VisibleItems.ToList();
        ReviewPanel.Visibility = Visibility.Visible;
        ReviewTitle.Text = $"每日回顾 · {day:MM月dd日}";
        var dayChanged = day != _reviewDay;
        _reviewDay = day;
        if (visible.Count == 0)
        {
            ReviewList.ItemsSource = null;
            ReviewCount.Text = "";
            ReviewScroll.Visibility = Visibility.Collapsed;
            ReviewNav.Visibility = Visibility.Collapsed;
            ReviewEmpty.Visibility = Visibility.Visible;
            if (_data.Items.Count > 0)
            {
                ReviewEmptyTitle.Text = "没有可回顾的内容";
                ReviewEmptyHint.Text = "条目都在回收站里，恢复后就会出现在这里";
            }
            else
            {
                ReviewEmptyTitle.Text = "还没有可回顾的内容";
                ReviewEmptyHint.Text = "试试点右上角「＋ 新建灵感」写一条吧，之后它会出现在这里";
            }
            return;
        }
        var picked = DailyReview.Pick(visible, day);
        var vms = new List<ItemVm>(picked.Count);
        foreach (var item in picked)
        {
            if (!_vms.TryGetValue(item.Id, out var vm) || vm.Source != item) _vms[item.Id] = vm = new ItemVm(item);
            vms.Add(vm);
        }
        ReviewList.ItemsSource = vms;
        ReviewCount.Text = $"{vms.Count} 条";
        ReviewScroll.Visibility = Visibility.Visible;
        ReviewNav.Visibility = Visibility.Visible;
        ReviewEmpty.Visibility = Visibility.Collapsed;
        if (dayChanged) ReviewScroll.ScrollToHorizontalOffset(0);
    }

    private void ReviewCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
        {
            SelectItem(id);
            DetailScroll.ScrollToTop();
        }
    }

    private void ReviewScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        ReviewScroll.ScrollToHorizontalOffset(ReviewScroll.HorizontalOffset - e.Delta);
        e.Handled = true;
    }

    private void BtnReviewPrev_Click(object sender, RoutedEventArgs e) =>
        ReviewScroll.ScrollToHorizontalOffset(ReviewScroll.HorizontalOffset - 214);

    private void BtnReviewNext_Click(object sender, RoutedEventArgs e) =>
        ReviewScroll.ScrollToHorizontalOffset(ReviewScroll.HorizontalOffset + 214);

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

        var counts = new Dictionary<string, int>();
        foreach (var item in visible)
            foreach (var tag in item.Tags)
                counts[tag] = counts.GetValueOrDefault(tag) + 1;
        var tags = counts.Keys.OrderBy(t => t).ToList();
        var key = string.Join("\n", tags);
        if (key == _lastTagKey)
        {
            foreach (var tag in tags)
                if (_tagCountTexts.TryGetValue(tag, out var tb)) tb.Text = counts[tag].ToString();
            return;
        }
        _lastTagKey = key;
        _tagCountTexts.Clear();
        _suppressEvents = true;
        TagNavList.Items.Clear();
        if (tags.Count == 0)
            TagNavList.Items.Add(new ListBoxItem { Content = new TextBlock { Text = "暂无标签", FontSize = 12, Foreground = (Brush)FindResource("MutedBrush") }, IsEnabled = false, Tag = "" });
        foreach (var tag in tags)
        {
            var sp = new DockPanel();
            var cnt = new TextBlock { Text = counts[tag].ToString(), FontSize = 12, Foreground = (Brush)FindResource("MutedBrush") };
            DockPanel.SetDock(cnt, Dock.Right);
            sp.Children.Add(cnt);
            sp.Children.Add(new TextBlock { Text = tag, FontSize = 13 });
            var row = new ListBoxItem { Content = sp, Tag = "tag:" + tag };
            TagNavList.Items.Add(row);
            _tagCountTexts[tag] = cnt;
            if (_filter == "tag:" + tag) TagNavList.SelectedItem = row;
        }
        _suppressEvents = false;
    }

    private List<Item> FilteredItems()
    {
        var q = _search.Trim();
        var typeFilter = _filter switch
        {
            "inspiration" => ItemType.Inspiration,
            "plan" => ItemType.Plan,
            "solution" => ItemType.Solution,
            "project" => ItemType.Project,
            _ => (ItemType?)null
        };
        var tagFilter = _filter.StartsWith("tag:") ? _filter[4..] : null;
        return VisibleItems
            .Where(i => tagFilter != null ? i.Tags.Contains(tagFilter) : typeFilter == null || i.Type == typeFilter)
            .Where(i => q.Length == 0 || i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || i.Content.Contains(q, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(i => i.UpdatedAtLocal)
            .ToList();
    }

    private void RefreshList()
    {
        var items = FilteredItems();
        var vms = new List<ItemVm>(items.Count);
        foreach (var item in items)
        {
            if (!_vms.TryGetValue(item.Id, out var vm) || vm.Source != item) _vms[item.Id] = vm = new ItemVm(item);
            vms.Add(vm);
        }
        _suppressEvents = true;
        ItemList.ItemsSource = vms;
        ItemList.SelectedItem = vms.FirstOrDefault(v => v.Id == _selectedId);
        _suppressEvents = false;

        ListEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ListEmpty.Text = _search.Trim().Length > 0 || _filter != "all" ? "没有符合条件的条目" : "还没有条目，点「＋ 新建灵感」开始";
        ListCount.Text = $"{items.Count} 条";
    }

    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || NavList.SelectedItem is not ListBoxItem li) return;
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
        _suppressEvents = true;
        NavList.SelectedItem = null;
        _suppressEvents = false;
        _filter = tag;
        ListTitle.Text = "标签 · " + tag[4..];
        RefreshList();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 && !SearchBox.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private void ItemList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || ItemList.SelectedItem is not ItemVm vm) return;
        SelectItem(vm.Id);
    }

    private void SelectItem(string? id)
    {
        if (id == _selectedId) return;
        if (!CommitDraft()) return;
        _selectedId = id;
        RefreshDetail();
        _suppressEvents = true;
        ItemList.SelectedItem = ItemList.Items.Cast<ItemVm>().FirstOrDefault(v => v.Id == id);
        _suppressEvents = false;
    }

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
            SetMarkdownPreview(false, focusEditor: false);
        }
        UpdateDetailMeta(item);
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
        for (int guard = 0; cur != null && guard < 20; guard++)
        {
            parts.Insert(0, string.IsNullOrWhiteSpace(cur.Title) ? "（无标题）" : cur.Title);
            cur = cur.ParentId == null ? null : _data.Items.FirstOrDefault(i => i.Id == cur.ParentId);
        }
        Breadcrumb.Text = "上级：" + string.Join("  ›  ", parts);
        Breadcrumb.Visibility = parts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderStars(Item item)
    {
        var gold = (Brush)FindResource("GoldBrush");
        for (int n = 1; n <= 5; n++)
            _stars[n - 1].Foreground = n <= item.Importance ? gold : EmptyStarBrush;
    }

    private void SetImportance(Item? editing, int value)
    {
        if (editing == null) return;
        if (!CommitDraft()) return;
        var target = _data.Items.FirstOrDefault(i => i.Id == editing.Id);
        if (target == null) return;
        target.Importance = target.Importance == value ? 0 : value;
        try { _store.Persist(_data); } catch (Exception ex) { ShowError(ex); return; }
        _editing = target.DeepClone();
        RenderStars(target);
        if (_vms.TryGetValue(target.Id, out var vm)) { vm.Refresh(); }
        RefreshDailyReview();
        RefreshList();
    }

    private void RenderTags(Item item)
    {
        TagList.Items.Clear();
        foreach (var tag in item.Tags)
        {
            var chip = new Border
            {
                Background = (Brush)FindResource("AccentSoftBrush"), CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 3, 6, 3), Margin = new Thickness(0, 0, 6, 5)
            };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock { Text = tag, FontSize = 12, Foreground = (Brush)FindResource("AccentBrush") });
            var x = new TextBlock
            {
                Text = "×", FontSize = 12, Margin = new Thickness(6, 0, 0, 0),
                Foreground = (Brush)FindResource("MutedBrush"), Cursor = Cursors.Hand, ToolTip = "移除标签"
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
        ChildrenPanel.Visibility = kids.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (kids.Count == 0) return;
        ChildrenPanel.Children.Add(new TextBlock
        {
            Text = $"下级条目（{kids.Count}）", FontSize = 12,
            Foreground = (Brush)FindResource("MutedBrush"), Margin = new Thickness(0, 0, 0, 8)
        });
        foreach (var kid in kids)
        {
            var kidId = kid.Id;
            var btn = new Button
            {
                Style = (Style)FindResource("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left,
                HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(10, 6, 12, 6),
                Content = $"{kid.Type.Label()} · {(string.IsNullOrWhiteSpace(kid.Title) ? "（无标题）" : kid.Title)}"
            };
            btn.Click += (_, _) => SelectItem(kidId);
            ChildrenPanel.Children.Add(btn);
        }
    }

    private void UpdateDeriveMenu(Item item)
    {
        BtnDerive.Visibility = item.Type == ItemType.Project ? Visibility.Collapsed : Visibility.Visible;
        if (_deriveType == item.Type) return;
        _deriveType = item.Type;
        var menu = new ContextMenu();
        for (var t = item.Type + 1; t <= ItemType.Project; t++)
        {
            var target = t;
            var mi = new MenuItem { Header = $"派生为{target.Label()}" };
            mi.Click += (_, _) => Derive(item.Id, target);
            menu.Items.Add(mi);
        }
        BtnDerive.ContextMenu = menu;
    }

    private void BtnDerive_Click(object sender, RoutedEventArgs e)
    {
        if (BtnDerive.ContextMenu == null) return;
        BtnDerive.ContextMenu.PlacementTarget = BtnDerive;
        BtnDerive.ContextMenu.IsOpen = true;
    }

    private void Derive(string parentId, ItemType type)
    {
        if (!CommitDraft()) return;
        if (!_data.Items.Any(i => i.Id == parentId)) return;
        try
        {
            var child = _store.SaveItem(_data, new Item { Type = type, ParentId = parentId });
            _selectedId = child.Id;
            _editing = null;
            RefreshAll();
            TitleBox.Focus();
        }
        catch (Exception ex) { ShowError(ex); }
    }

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

    private void BtnModeEdit_Click(object sender, RoutedEventArgs e) => SetMarkdownPreview(false);
    private void BtnModePreview_Click(object sender, RoutedEventArgs e) => SetMarkdownPreview(true);

    private void SetMarkdownPreview(bool preview, bool focusEditor = true)
    {
        if (preview)
        {
            if (!CommitDraft()) { SyncModeButtons(); return; }
            MarkdownViewer.Document = MarkdownRenderer.ToFlowDocument(ContentBox.Text, Application.Current.Resources);
            ContentBox.Visibility = Visibility.Collapsed;
            MarkdownViewer.Visibility = Visibility.Visible;
        }
        else
        {
            ContentBox.Visibility = Visibility.Visible;
            MarkdownViewer.Visibility = Visibility.Collapsed;
            if (focusEditor) ContentBox.Focus();
        }
        _markdownPreview = preview;
        SyncModeButtons();
    }

    private void SyncModeButtons()
    {
        BtnModeEdit.IsChecked = !_markdownPreview;
        BtnModePreview.IsChecked = _markdownPreview;
    }

    private void TypeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || _editing == null || TypeBox.SelectedIndex < 0) return;
        var newType = (ItemType)TypeBox.SelectedIndex;
        if (newType == _editing.Type) return;
        _editing.Type = newType;
        if (CommitDraft()) return;
        _suppressEvents = true;
        TypeBox.SelectedIndex = (int)_data.Items.First(i => i.Id == _editing.Id).Type;
        _suppressEvents = false;
    }

    private void MarkDirty()
    {
        _draftDirty = true;
        SaveStatus.Text = "编辑中…";
        _saveTimer.Stop();
        _saveTimer.Start();
    }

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
            RefreshDailyReview();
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

    private void UpdateDetailMeta(Item item) =>
        MetaText.Text = $"创建于 {item.CreatedAtLocal:yyyy-MM-dd HH:mm}" +
                        (item.UpdatedAt != item.CreatedAt ? $"  ·  更新于 {item.UpdatedAtLocal:yyyy-MM-dd HH:mm}" : "");

    private void BtnTrash_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null) return;
        var item = _data.Items.FirstOrDefault(i => i.Id == _editing.Id);
        if (item == null) return;
        if (MessageBox.Show($"确定要删除「{(string.IsNullOrWhiteSpace(item.Title) ? "（无标题）" : item.Title)}」吗？\n删除后可在左侧「回收站」中找回。",
                "灵感管理", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        try { _store.TrashItem(_data, item.Id); } catch (Exception ex) { ShowError(ex); return; }
        _saveTimer.Stop();
        _draftDirty = false;
        _editing = null;
        _selectedId = null;
        RefreshAll();
    }

    private void BtnAddTag_Click(object sender, RoutedEventArgs e) => AddTagFromInput();

    private void TagInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        AddTagFromInput();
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
        if (_editing.Tags.Contains(val)) { TagInput.Text = ""; return; }
        if (_editing.Tags.Count >= Store.MaxTags)
        {
            MessageBox.Show($"标签过多（最多 {Store.MaxTags} 个）", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _editing.Tags.Add(val);
        TagInput.Text = "";
        if (CommitDraft()) RenderTags(_editing);
    }

    private void RemoveTag(string itemId, string tag)
    {
        if (_editing == null || !CommitDraft()) return;
        _editing.Tags.Remove(tag);
        if (CommitDraft()) RenderTags(_editing);
    }

    private void BtnNew_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitDraft()) return;
        try
        {
            var item = _store.SaveItem(_data, new Item { Type = ItemType.Inspiration });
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

    private void BtnBin_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitDraft()) return;
        var win = new Views.BinWindow(_store, _data) { Owner = this };
        win.ShowDialog();
        LoadAll();
    }

    private void BtnDataFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_store.UserDataDir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_store.UserDataDir}\"") { UseShellExecute = true });
    }

    private void BtnBackups_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitDraft()) return;
        if (new Views.BackupWindow(_store) { Owner = this }.ShowDialog() == true) LoadAll();
    }

    private void BtnExport_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitDraft()) return;
        var dlg = new SaveFileDialog
        {
            Title = "导出数据", FileName = $"灵感管理-导出-{Store.TimestampNow()}.json", Filter = "JSON 文件 (*.json)|*.json"
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            _store.ExportTo(dlg.FileName, _data);
            MessageBox.Show($"数据已导出到：\n{dlg.FileName}", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex) { ShowError(ex); }
    }

    private void RenderNotice()
    {
        if (_notice == null) { NoticeBar.Visibility = Visibility.Collapsed; return; }
        NoticeBar.Visibility = Visibility.Visible;
        NoticeText.Text = _notice.Message;
        BtnNoticeRestore.Visibility = _notice.Kind == "corrupt" ? Visibility.Visible : Visibility.Collapsed;
        NoticeBar.Background = new SolidColorBrush(_notice.Kind == "corrupt" ? Color.FromRgb(0xF7, 0xE7, 0xE4) : Color.FromRgb(0xFF, 0xF6, 0xDC));
    }

    private void BtnNoticeDismiss_Click(object sender, RoutedEventArgs e)
    {
        _notice = null;
        RenderNotice();
    }

    private void BtnNoticeRestore_Click(object sender, RoutedEventArgs e)
    {
        if (new Views.BackupWindow(_store) { Owner = this }.ShowDialog() == true) LoadAll();
    }

    private static void ShowError(Exception ex) =>
        MessageBox.Show($"操作失败：{ex.Message}", "灵感管理", MessageBoxButton.OK, MessageBoxImage.Warning);

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mod = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (mod && e.Key == Key.S) { e.Handled = true; CommitDraft(); }
        else if (mod && e.Key == Key.F) { e.Handled = true; SearchBox.Focus(); SearchBox.SelectAll(); }
        else if (mod && e.Key == Key.N) { e.Handled = true; BtnNew_Click(sender, e); }
        else if (mod && e.Key == Key.P && _editing != null) { e.Handled = true; SetMarkdownPreview(!_markdownPreview); }
        else if (e.Key == Key.Escape && BtnDerive.ContextMenu?.IsOpen == true) BtnDerive.ContextMenu.IsOpen = false;
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!CommitDraft()) e.Cancel = true;
    }
}
