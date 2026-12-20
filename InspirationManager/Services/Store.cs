using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using InspirationManager.Models;

namespace InspirationManager.Services;

/// <summary>
/// 数据存储层：读写 data.json、自愈式校验、原子写入、自动备份、备份恢复、导出。
/// 数据目录位于 %APPDATA%\灵感管理，与旧版 Electron 版本共用同一份数据。
/// </summary>
public sealed class Store
{
    public const int MaxTitle = 200;
    public const int MaxContent = 200000;
    public const int MaxTags = 50;
    public const int MaxTagLen = 30;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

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

    // ---------- 时间戳 ----------

    public static string TimestampNow() => DateTime.Now.ToString("yyyyMMdd-HHmmss");
    public static string NowIso() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

    // ---------- 读取与自愈 ----------

    public LoadResult Load()
    {
        if (!File.Exists(DataFile))
            return new LoadResult { Data = new AppData() };

        string text;
        try
        {
            text = File.ReadAllText(DataFile);
        }
        catch (Exception ex)
        {
            return new LoadResult
            {
                Data = new AppData(),
                Notice = new DataNotice
                {
                    Kind = "corrupt",
                    Message = $"无法读取数据文件（{ex.Message}），请检查数据文件夹",
                    LatestBackup = ListBackups().FirstOrDefault()?.Name
                }
            };
        }

        try
        {
            var raw = JsonSerializer.Deserialize<AppData>(text, JsonOptions)
                      ?? throw new JsonException("数据为空");
            var (data, issues) = Normalize(raw);
            if (issues.Count > 0)
            {
                Persist(data);
                return new LoadResult
                {
                    Data = data,
                    Notice = new DataNotice { Kind = "repaired", Message = $"检测到 {issues.Count} 处数据异常，已自动修复" }
                };
            }
            return new LoadResult { Data = data };
        }
        catch (Exception ex)
        {
            var corruptName = $"data.corrupt-{TimestampNow()}.json";
            bool moved = true;
            try
            {
                File.Move(DataFile, Path.Combine(UserDataDir, corruptName), overwrite: true);
            }
            catch
            {
                moved = false;
            }
            var latest = ListBackups().FirstOrDefault()?.Name;
            return new LoadResult
            {
                Data = new AppData(),
                Notice = new DataNotice
                {
                    Kind = "corrupt",
                    CorruptFile = moved ? corruptName : null,
                    LatestBackup = latest,
                    Message = moved
                        ? $"数据文件无法读取（{ex.Message}），已保留为 {corruptName}{(latest != null ? $"，可恢复最近备份 {latest}" : "")}"
                        : $"数据文件无法读取（{ex.Message}），且无法移走原文件"
                }
            };
        }
    }

    /// <summary>自愈式校验：修复无效字段、断链、层级方向错误，拆环。不丢条目。</summary>
    public static (AppData Data, List<string> Issues) Normalize(AppData raw)
    {
        var issues = new List<string>();
        var now = NowIso();
        var seen = new HashSet<string>();
        var items = new List<Item>();

        foreach (var src in raw.Items ?? new List<Item>())
        {
            if (src == null)
            {
                issues.Add("跳过空条目");
                continue;
            }
            var id = string.IsNullOrWhiteSpace(src.Id) ? null : src.Id;
            if (id == null || seen.Contains(id))
            {
                id = Guid.NewGuid().ToString();
                issues.Add("修复缺失或重复的条目 ID");
            }
            seen.Add(id);

            if (!Enum.IsDefined(typeof(ItemType), src.Type))
                issues.Add("修复无效的条目类型");

            var tags = new List<string>();
            foreach (var rawTag in src.Tags ?? new List<string>())
            {
                if (string.IsNullOrWhiteSpace(rawTag)) continue;
                var t = rawTag.Trim();
                if (t.Length > MaxTagLen || tags.Contains(t)) continue;
                if (tags.Count >= MaxTags) break;
                tags.Add(t);
            }

            items.Add(new Item
            {
                Id = id,
                Type = Enum.IsDefined(typeof(ItemType), src.Type) ? src.Type : ItemType.Inspiration,
                Title = Truncate(src.Title ?? "", MaxTitle),
                Content = Truncate(src.Content ?? "", MaxContent),
                Importance = Math.Clamp(src.Importance, 0, 5),
                ParentId = string.IsNullOrWhiteSpace(src.ParentId) ? null : src.ParentId,
                Tags = tags,
                CreatedAt = string.IsNullOrWhiteSpace(src.CreatedAt) ? now : src.CreatedAt,
                UpdatedAt = string.IsNullOrWhiteSpace(src.UpdatedAt) ? now : src.UpdatedAt,
                TrashedAt = string.IsNullOrWhiteSpace(src.TrashedAt) ? null : src.TrashedAt
            });
        }

        var byId = items.ToDictionary(i => i.Id);

        // 修复无效父级引用与不符合层级方向的父子关系
        foreach (var item in items)
        {
            if (item.ParentId == null) continue;
            if (!byId.TryGetValue(item.ParentId, out var parent) || item.ParentId == item.Id)
            {
                item.ParentId = null;
                issues.Add("移除无效的父级引用");
            }
            else if (parent.Type >= item.Type)
            {
                item.ParentId = null;
                issues.Add("移除不符合层级方向的父子关系");
            }
        }

        // 拆环
        var state = new Dictionary<string, int>(); // 1 访问中 2 已完成
        void Visit(Item item)
        {
            if (state.TryGetValue(item.Id, out var s) && s == 2) return;
            if (s == 1)
            {
                item.ParentId = null;
                issues.Add("移除循环的父子关系");
                state[item.Id] = 2;
                return;
            }
            state[item.Id] = 1;
            if (item.ParentId != null && byId.TryGetValue(item.ParentId, out var parent))
                Visit(parent);
            state[item.Id] = 2;
        }
        foreach (var item in items) Visit(item);

        return (new AppData { Version = 1, Items = items }, issues);
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    // ---------- 原子写入与备份 ----------

    public void Persist(AppData data)
    {
        Directory.CreateDirectory(UserDataDir);
        BackupIfNeeded();

        // 保留上一份可用数据
        try
        {
            if (File.Exists(DataFile)) File.Copy(DataFile, PrevFile, overwrite: true);
        }
        catch { /* 快照失败不阻塞保存 */ }

        var text = JsonSerializer.Serialize(data, JsonOptions);
        var tmp = DataFile + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, DataFile, overwrite: true); // 原子替换
    }

    private static readonly System.Text.RegularExpressions.Regex BackupRe =
        new(@"^data-(\d{4})(\d{2})(\d{2})-(\d{2})(\d{2})(\d{2})\.json$", System.Text.RegularExpressions.RegexOptions.Compiled);

    public List<BackupEntry> ListBackups()
    {
        if (!Directory.Exists(BackupDir)) return new List<BackupEntry>();
        var list = new List<BackupEntry>();
        foreach (var name in Directory.GetFiles(BackupDir).Select(Path.GetFileName).Where(n => n != null && BackupRe.IsMatch(n)))
        {
            var m = BackupRe.Match(name!);
            var time = new DateTime(
                int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value),
                int.Parse(m.Groups[4].Value), int.Parse(m.Groups[5].Value), int.Parse(m.Groups[6].Value));
            list.Add(new BackupEntry
            {
                Name = name!,
                Size = new FileInfo(Path.Combine(BackupDir, name!)).Length,
                LocalTime = time
            });
        }
        return list.OrderByDescending(b => b.Name).ToList();
    }

    /// <summary>启动 / 写入前调用：距上次备份超过 24 小时才备份，最多保留 20 份。</summary>
    public void BackupIfNeeded()
    {
        try
        {
            Directory.CreateDirectory(BackupDir);
            if (!File.Exists(DataFile)) return;

            // 损坏的文件不进入备份
            try
            {
                JsonSerializer.Deserialize<AppData>(File.ReadAllText(DataFile), JsonOptions);
            }
            catch
            {
                return;
            }

            var backups = ListBackups();
            bool need = true;
            if (backups.Count > 0)
                need = (DateTime.Now - backups[0].LocalTime).TotalHours > 24;
            if (!need) return;

            File.Copy(DataFile, Path.Combine(BackupDir, $"data-{TimestampNow()}.json"), overwrite: true);
            var all = ListBackups();
            foreach (var old in all.Skip(20))
                File.Delete(Path.Combine(BackupDir, old.Name));
        }
        catch { /* 备份失败不阻塞主流程 */ }
    }

    // ---------- 备份恢复与导出 ----------

    public void RestoreBackup(string name)
    {
        if (!BackupRe.IsMatch(name)) throw new InvalidOperationException("无效的备份文件名");
        var file = Path.Combine(BackupDir, name);
        if (!File.Exists(file)) throw new InvalidOperationException("备份文件不存在");

        AppData parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<AppData>(File.ReadAllText(file), JsonOptions)
                     ?? throw new JsonException("备份为空");
        }
        catch
        {
            throw new InvalidOperationException("备份文件已损坏，无法恢复");
        }

        var (data, _) = Normalize(parsed);

        // 恢复前把当前数据另存一份，选错还能找回
        try
        {
            if (File.Exists(DataFile))
                File.Copy(DataFile, Path.Combine(UserDataDir, $"data.before-restore-{TimestampNow()}.json"), overwrite: true);
        }
        catch { /* 快照失败不阻塞恢复 */ }

        Persist(data);
    }

    public void ExportTo(string path, AppData data)
    {
        var text = JsonSerializer.Serialize(data, JsonOptions);
        File.WriteAllText(path, text);
    }

    // ---------- 业务操作（校验后写入） ----------

    public Item SaveItem(AppData data, Item input)
    {
        var now = NowIso();

        if (!string.IsNullOrEmpty(input.Id) && data.Items.Any(i => i.Id == input.Id))
        {
            var item = data.Items.First(i => i.Id == input.Id);
            if (item.IsTrashed) throw new InvalidOperationException("回收站中的条目不能直接编辑，请先恢复");

            if (input.Type != item.Type || input.ParentId != item.ParentId)
            {
                if (!Enum.IsDefined(typeof(ItemType), input.Type)) throw new InvalidOperationException("无效的条目类型");
                ValidateHierarchy(data.Items, item, input.ParentId, input.Type);
            }

            item.Title = Truncate(input.Title ?? item.Title, MaxTitle);
            item.Content = Truncate(input.Content ?? item.Content, MaxContent);
            item.Type = input.Type;
            item.Importance = Math.Clamp(input.Importance, 0, 5);
            item.Tags = CleanTags(input.Tags);
            item.ParentId = string.IsNullOrWhiteSpace(input.ParentId) ? null : input.ParentId;
            item.UpdatedAt = now;

            Persist(data);
            return item;
        }

        var type = Enum.IsDefined(typeof(ItemType), input.Type) ? input.Type : ItemType.Inspiration;
        var parentId = string.IsNullOrWhiteSpace(input.ParentId) ? null : input.ParentId;
        ValidateHierarchy(data.Items, input, parentId, type);

        var created = new Item
        {
            Id = Guid.NewGuid().ToString(),
            Type = type,
            Title = Truncate(input.Title ?? "", MaxTitle),
            Content = Truncate(input.Content ?? "", MaxContent),
            Importance = Math.Clamp(input.Importance, 0, 5),
            ParentId = parentId,
            Tags = CleanTags(input.Tags),
            CreatedAt = now,
            UpdatedAt = now,
            TrashedAt = null
        };
        data.Items.Add(created);
        Persist(data);
        return created;
    }

    public Item TrashItem(AppData data, string id)
    {
        var item = data.Items.FirstOrDefault(i => i.Id == id) ?? throw new InvalidOperationException("条目不存在");
        if (item.IsTrashed) throw new InvalidOperationException("条目已在回收站中");
        item.TrashedAt = NowIso();
        item.UpdatedAt = item.TrashedAt;
        Persist(data);
        return item;
    }

    public Item RestoreItem(AppData data, string id)
    {
        var item = data.Items.FirstOrDefault(i => i.Id == id) ?? throw new InvalidOperationException("条目不存在");
        if (!item.IsTrashed) throw new InvalidOperationException("条目不在回收站中");
        item.TrashedAt = null;
        item.UpdatedAt = NowIso();
        Persist(data);
        return item;
    }

    public void PurgeItem(AppData data, string id)
    {
        var idx = data.Items.FindIndex(i => i.Id == id);
        if (idx < 0 || !data.Items[idx].IsTrashed) throw new InvalidOperationException("只能彻底删除回收站中的条目");
        var removed = data.Items[idx];
        data.Items.RemoveAt(idx);
        foreach (var other in data.Items.Where(i => i.ParentId == removed.Id))
            other.ParentId = null;
        Persist(data);
    }

    /// <summary>批量更新：一次校验、一次落盘，要么全部成功要么全部失败。</summary>
    public int UpdateMany(AppData data, IEnumerable<string> ids, int? importance = null, string? addTag = null, string? removeTag = null)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0) throw new InvalidOperationException("未选择任何条目");

        var targets = new List<Item>();
        foreach (var id in idList)
        {
            var item = data.Items.FirstOrDefault(i => i.Id == id) ?? throw new InvalidOperationException("选中的条目不存在");
            if (item.IsTrashed) throw new InvalidOperationException("选中的条目已在回收站中");
            targets.Add(item);
        }

        string? tagToAdd = null;
        if (addTag != null)
        {
            tagToAdd = addTag.Trim();
            if (tagToAdd.Length == 0) throw new InvalidOperationException("标签不能为空");
            if (tagToAdd.Length > MaxTagLen) throw new InvalidOperationException($"标签过长（最多 {MaxTagLen} 个字符）");
        }

        // 先算出每个条目的新标签，全部校验通过后再统一应用
        var updates = new List<(Item Item, List<string> Tags)>();
        foreach (var item in targets)
        {
            var tags = new List<string>(item.Tags);
            if (removeTag != null) tags.RemoveAll(t => t == removeTag);
            if (tagToAdd != null && !tags.Contains(tagToAdd))
            {
                if (tags.Count >= MaxTags) throw new InvalidOperationException($"标签过多（最多 {MaxTags} 个）");
                tags.Add(tagToAdd);
            }
            updates.Add((item, tags));
        }

        var now = NowIso();
        foreach (var (item, tags) in updates)
        {
            if (importance.HasValue) item.Importance = Math.Clamp(importance.Value, 0, 5);
            item.Tags = tags;
            item.UpdatedAt = now;
        }

        Persist(data);
        return targets.Count;
    }

    private static List<string> CleanTags(IEnumerable<string>? raw)
    {
        var result = new List<string>();
        foreach (var r in raw ?? Enumerable.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(r)) continue;
            var t = r.Trim();
            if (t.Length > MaxTagLen) throw new InvalidOperationException($"标签过长（最多 {MaxTagLen} 个字符）");
            if (!result.Contains(t)) result.Add(t);
            if (result.Count > MaxTags) throw new InvalidOperationException($"标签过多（最多 {MaxTags} 个）");
        }
        return result;
    }

    private static void ValidateHierarchy(List<Item> items, Item item, string? parentId, ItemType newType)
    {
        if (parentId != null)
        {
            var parent = items.FirstOrDefault(i => i.Id == parentId)
                         ?? throw new InvalidOperationException("父条目不存在");
            if (parent.IsTrashed) throw new InvalidOperationException("父条目在回收站中，不能在其下创建或移动条目");
            if (parent.Type >= newType) throw new InvalidOperationException("只能派生出更下一级的类型");

            var seen = new HashSet<string>();
            Item? cur = parent;
            while (cur != null)
            {
                if (cur.Id == item.Id) throw new InvalidOperationException("不能把条目挂到自己的下级");
                if (!seen.Add(cur.Id)) break;
                cur = cur.ParentId != null ? items.FirstOrDefault(i => i.Id == cur.ParentId) : null;
            }
        }

        foreach (var child in items.Where(c => c.ParentId == item.Id))
        {
            if (newType >= child.Type)
                throw new InvalidOperationException("该条目下有更下级的派生条目，不能改为这个类型");
        }
    }
}
