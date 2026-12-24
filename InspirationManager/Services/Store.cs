using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using InspirationManager.Models;

namespace InspirationManager.Services;

public sealed class Store
{
    public const int MaxTitle = 200, MaxContent = 200000, MaxTags = 50, MaxTagLen = 30;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private static readonly Regex BackupRe = new(@"^data-(\d{8}-\d{6})\.json$", RegexOptions.Compiled);

    private DateTime _nextBackupCheck = DateTime.MinValue;

    public string UserDataDir { get; }
    public string DataFile => Path.Combine(UserDataDir, "data.json");
    private string PrevFile => Path.Combine(UserDataDir, "data.prev.json");
    private string BackupDir => Path.Combine(UserDataDir, "backups");

    public Store(string? userDataDir = null)
    {
        UserDataDir = userDataDir
            ?? Environment.GetEnvironmentVariable("IM_USER_DATA_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "灵感管理");
    }

    public static string TimestampNow() => DateTime.Now.ToString("yyyyMMdd-HHmmss");
    public static string NowIso() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
    private static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    public LoadResult Load()
    {
        if (!File.Exists(DataFile)) return new LoadResult();
        string text;
        try { text = File.ReadAllText(DataFile); }
        catch (Exception ex)
        {
            return Corrupt(null, $"无法读取数据文件（{ex.Message}），请检查数据文件夹");
        }
        try
        {
            var raw = JsonSerializer.Deserialize<AppData>(text, JsonOptions) ?? throw new JsonException("数据为空");
            var (data, issues) = Normalize(raw);
            if (issues.Count == 0) return new LoadResult { Data = data };
            Persist(data);
            return new LoadResult { Data = data, Notice = new DataNotice { Kind = "repaired", Message = $"检测到 {issues.Count} 处数据异常，已自动修复" } };
        }
        catch (Exception ex)
        {
            var name = $"data.corrupt-{TimestampNow()}.json";
            bool moved = true;
            try { File.Move(DataFile, Path.Combine(UserDataDir, name), overwrite: true); } catch { moved = false; }
            return Corrupt(moved ? name : null, moved
                ? $"数据文件无法读取（{ex.Message}），已保留为 {name}"
                : $"数据文件无法读取（{ex.Message}），且无法移走原文件");
        }
    }

    private LoadResult Corrupt(string? corruptFile, string message)
    {
        var latest = ListBackups().FirstOrDefault()?.Name;
        if (corruptFile != null && latest != null) message += $"，可恢复最近备份 {latest}";
        return new LoadResult { Notice = new DataNotice { Kind = "corrupt", CorruptFile = corruptFile, LatestBackup = latest, Message = message } };
    }

    public static (AppData Data, List<string> Issues) Normalize(AppData raw)
    {
        var issues = new List<string>();
        var now = NowIso();
        var seen = new HashSet<string>();
        var items = new List<Item>();
        foreach (var src in raw.Items ?? new())
        {
            if (src == null) { issues.Add("跳过空条目"); continue; }
            var id = NullIfBlank(src.Id);
            if (id == null || !seen.Add(id)) { id = Guid.NewGuid().ToString(); seen.Add(id); issues.Add("修复缺失或重复的条目 ID"); }
            var validType = Enum.IsDefined(typeof(ItemType), src.Type);
            if (!validType) issues.Add("修复无效的条目类型");
            var tags = new List<string>();
            foreach (var rt in src.Tags ?? new())
            {
                if (string.IsNullOrWhiteSpace(rt)) continue;
                var t = rt.Trim();
                if (t.Length > MaxTagLen || tags.Contains(t)) continue;
                if (tags.Count >= MaxTags) break;
                tags.Add(t);
            }
            items.Add(new Item
            {
                Id = id, Type = validType ? src.Type : ItemType.Inspiration,
                Title = Truncate(src.Title ?? "", MaxTitle), Content = Truncate(src.Content ?? "", MaxContent),
                Importance = Math.Clamp(src.Importance, 0, 5), ParentId = NullIfBlank(src.ParentId), Tags = tags,
                CreatedAt = string.IsNullOrWhiteSpace(src.CreatedAt) ? now : src.CreatedAt,
                UpdatedAt = string.IsNullOrWhiteSpace(src.UpdatedAt) ? now : src.UpdatedAt,
                TrashedAt = NullIfBlank(src.TrashedAt)
            });
        }

        var byId = items.ToDictionary(i => i.Id);
        foreach (var item in items)
        {
            if (item.ParentId == null) continue;
            if (!byId.TryGetValue(item.ParentId, out var parent) || item.ParentId == item.Id) { item.ParentId = null; issues.Add("移除无效的父级引用"); }
            else if (parent.Type >= item.Type) { item.ParentId = null; issues.Add("移除不符合层级方向的父子关系"); }
        }

        var state = new Dictionary<string, int>();
        void Visit(Item item)
        {
            if (state.TryGetValue(item.Id, out var s) && s == 2) return;
            if (s == 1) { item.ParentId = null; issues.Add("移除循环的父子关系"); state[item.Id] = 2; return; }
            state[item.Id] = 1;
            if (item.ParentId != null && byId.TryGetValue(item.ParentId, out var parent)) Visit(parent);
            state[item.Id] = 2;
        }
        foreach (var item in items) Visit(item);
        return (new AppData { Items = items }, issues);
    }

    public void Persist(AppData data)
    {
        Directory.CreateDirectory(UserDataDir);
        BackupIfNeeded();
        try { if (File.Exists(DataFile)) File.Copy(DataFile, PrevFile, overwrite: true); } catch { }
        var tmp = DataFile + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(data, JsonOptions));
        File.Move(tmp, DataFile, overwrite: true);
    }

    public List<BackupEntry> ListBackups()
    {
        if (!Directory.Exists(BackupDir)) return new();
        var list = new List<BackupEntry>();
        foreach (var path in Directory.GetFiles(BackupDir))
        {
            var name = Path.GetFileName(path);
            var m = BackupRe.Match(name);
            if (!m.Success || !DateTime.TryParseExact(m.Groups[1].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) continue;
            list.Add(new BackupEntry { Name = name, LocalTime = t, Size = new FileInfo(path).Length });
        }
        return list.OrderByDescending(b => b.Name).ToList();
    }

    public void BackupIfNeeded()
    {
        var now = DateTime.Now;
        if (now < _nextBackupCheck) return;
        try
        {
            if (!File.Exists(DataFile)) { _nextBackupCheck = now; return; }
            var backups = ListBackups();
            if (backups.Count > 0 && (now - backups[0].LocalTime).TotalHours <= 24)
            {
                _nextBackupCheck = backups[0].LocalTime.AddHours(24);
                return;
            }
            try { JsonSerializer.Deserialize<AppData>(File.ReadAllText(DataFile), JsonOptions); }
            catch { _nextBackupCheck = now.AddMinutes(10); return; }
            Directory.CreateDirectory(BackupDir);
            File.Copy(DataFile, Path.Combine(BackupDir, $"data-{TimestampNow()}.json"), overwrite: true);
            foreach (var old in ListBackups().Skip(20)) File.Delete(Path.Combine(BackupDir, old.Name));
            _nextBackupCheck = now.AddHours(24);
        }
        catch { _nextBackupCheck = now.AddMinutes(10); }
    }

    public void RestoreBackup(string name)
    {
        if (!BackupRe.IsMatch(name)) throw new InvalidOperationException("无效的备份文件名");
        var file = Path.Combine(BackupDir, name);
        if (!File.Exists(file)) throw new InvalidOperationException("备份文件不存在");
        AppData parsed;
        try { parsed = JsonSerializer.Deserialize<AppData>(File.ReadAllText(file), JsonOptions) ?? throw new JsonException("备份为空"); }
        catch { throw new InvalidOperationException("备份文件已损坏，无法恢复"); }
        var (data, _) = Normalize(parsed);
        try
        {
            if (File.Exists(DataFile)) File.Copy(DataFile, Path.Combine(UserDataDir, $"data.before-restore-{TimestampNow()}.json"), overwrite: true);
        }
        catch { }
        Persist(data);
    }

    public void ExportTo(string path, AppData data) => File.WriteAllText(path, JsonSerializer.Serialize(data, JsonOptions));

    public Item SaveItem(AppData data, Item input)
    {
        var now = NowIso();
        var existing = !string.IsNullOrEmpty(input.Id) ? data.Items.FirstOrDefault(i => i.Id == input.Id) : null;
        if (existing != null)
        {
            if (existing.IsTrashed) throw new InvalidOperationException("回收站中的条目不能直接编辑，请先恢复");
            if (input.Type != existing.Type || input.ParentId != existing.ParentId)
            {
                if (!Enum.IsDefined(typeof(ItemType), input.Type)) throw new InvalidOperationException("无效的条目类型");
                ValidateHierarchy(data.Items, existing, input.ParentId, input.Type);
            }
            existing.Title = Truncate(input.Title ?? existing.Title, MaxTitle);
            existing.Content = Truncate(input.Content ?? existing.Content, MaxContent);
        }
        else
        {
            if (!Enum.IsDefined(typeof(ItemType), input.Type)) input.Type = ItemType.Inspiration;
            input.ParentId = NullIfBlank(input.ParentId);
            ValidateHierarchy(data.Items, input, input.ParentId, input.Type);
            existing = new Item
            {
                Id = Guid.NewGuid().ToString(), CreatedAt = now, Title = Truncate(input.Title ?? "", MaxTitle),
                Content = Truncate(input.Content ?? "", MaxContent), ParentId = input.ParentId
            };
            data.Items.Add(existing);
        }
        existing.Type = input.Type;
        existing.Importance = Math.Clamp(input.Importance, 0, 5);
        existing.Tags = CleanTags(input.Tags);
        existing.ParentId = NullIfBlank(input.ParentId);
        existing.UpdatedAt = now;
        Persist(data);
        return existing;
    }

    private Item Get(AppData data, string id) => data.Items.FirstOrDefault(i => i.Id == id) ?? throw new InvalidOperationException("条目不存在");

    public Item TrashItem(AppData data, string id)
    {
        var item = Get(data, id);
        if (item.IsTrashed) throw new InvalidOperationException("条目已在回收站中");
        item.TrashedAt = item.UpdatedAt = NowIso();
        Persist(data);
        return item;
    }

    public Item RestoreItem(AppData data, string id)
    {
        var item = Get(data, id);
        if (!item.IsTrashed) throw new InvalidOperationException("条目不在回收站中");
        item.TrashedAt = null;
        item.UpdatedAt = NowIso();
        Persist(data);
        return item;
    }

    public void PurgeItem(AppData data, string id)
    {
        var item = Get(data, id);
        if (!item.IsTrashed) throw new InvalidOperationException("只能彻底删除回收站中的条目");
        data.Items.Remove(item);
        foreach (var other in data.Items.Where(i => i.ParentId == id)) other.ParentId = null;
        Persist(data);
    }

    private static List<string> CleanTags(IEnumerable<string>? raw)
    {
        var result = new List<string>();
        foreach (var r in raw ?? Enumerable.Empty<string>())
        {
            var t = r?.Trim();
            if (string.IsNullOrEmpty(t) || result.Contains(t)) continue;
            if (t.Length > MaxTagLen) throw new InvalidOperationException($"标签过长（最多 {MaxTagLen} 个字符）");
            if (result.Count >= MaxTags) throw new InvalidOperationException($"标签过多（最多 {MaxTags} 个）");
            result.Add(t);
        }
        return result;
    }

    private static void ValidateHierarchy(List<Item> items, Item item, string? parentId, ItemType newType)
    {
        Item? parent = null;
        foreach (var it in items)
        {
            if (parentId != null && it.Id == parentId) parent = it;
            if (it.ParentId == item.Id && newType >= it.Type)
                throw new InvalidOperationException("该条目下有更下级的派生条目，不能改为这个类型");
        }
        if (parentId == null) return;
        if (parent == null) throw new InvalidOperationException("父条目不存在");
        if (parent.IsTrashed) throw new InvalidOperationException("父条目在回收站中，不能在其下创建或移动条目");
        if (parent.Type >= newType) throw new InvalidOperationException("只能派生出更下一级的类型");
        var seen = new HashSet<string>();
        for (var cur = parent; cur != null; cur = cur.ParentId != null ? items.FirstOrDefault(i => i.Id == cur.ParentId) : null)
        {
            if (cur.Id == item.Id) throw new InvalidOperationException("不能把条目挂到自己的下级");
            if (!seen.Add(cur.Id)) break;
        }
    }
}
