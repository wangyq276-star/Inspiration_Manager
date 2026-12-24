# 灵感管理（Inspiration Manager）

一款本地优先的 Windows 桌面应用：随手记录灵感，并把它们逐步孵化成**计划**、**方案**、**项目**。

- 数据全部保存在本机，无网络依赖
- 四层孵化链路：灵感 → 计划 → 方案 → 项目，可逐级或跳级派生
- 自动保存 + 自动备份 + 回收站，误删可找回

> **v0.2.0 已用 C# / WPF 重写**，直接读写 `%APPDATA%\灵感管理\data.json`，与旧版数据格式完全兼容，老数据无需迁移。

## 核心概念

| 类型 | 说明 | 可派生为 |
| ---- | ---- | -------- |
| 灵感 | 一闪而过的想法 | 计划 / 方案 / 项目 |
| 计划 | 把灵感落成可执行的安排 | 方案 / 项目 |
| 方案 | 具体怎么做 | 项目 |
| 项目 | 正在推进的事 | — |

## 功能特性（v0.2.0 垂直切片）

- **三栏布局**：左侧导航（全部 / 按类型 / 按标签 / 回收站），中间条目卡片列表，右侧详情编辑（类型切换、面包屑、星级、标签、派生下级）
- **每日回顾**：中间栏顶部一排可横向滑动的回顾卡片，按本地日期固定随机打乱全部未删除条目（当天顺序固定、次日自动换一批），卡片顶部按类型配浅色色块（灵感暖金 / 计划青绿 / 方案雾蓝 / 项目陶土）；点击卡片在右侧打开详情，不改 `data.json` 结构
- **Markdown 渲染**：详情页正文支持 Markdown，正文上方「编辑 / 预览」切换（`Ctrl+P`）；预览模式渲染标题、粗体/斜体/删除线、无序/有序/任务列表、引用、代码块、行内代码、链接、表格、分隔线；列表卡片和每日回顾卡片摘要自动去掉 Markdown 标记显示纯文本；`data.json` 仍原样保存 Markdown 源码，旧数据兼容
- **自动保存**：标题、正文停止输入 450ms 后自动落盘，切换条目 / 关闭窗口前先保存；`Ctrl+S` 手动兜底
- **搜索与筛选**：标题 + 内容全文搜索；按类型、按标签筛选
- **派生**：仅允许向更下一级派生（可跳级）
- **回收站**：恢复、彻底删除（两次确认）；彻底删除会自动断开指向它的子条目
- **数据安全**：
  - 原子写入（临时文件 + 重命名），每次写入前保留 `data.prev.json` 快照
  - 数据损坏时自动保留现场并在顶部提示条说明，可一键从备份恢复
  - 加载时自愈：修复无效父级、层级方向错误、循环引用、非法字段，并提示修复数量
  - 写入校验：禁止自引用与成环、类型只能向下、限制标题 / 内容 / 标签长度与数量
  - 自动备份：距上次超过 24 小时触发，最多保留 20 份；恢复前自动另存 `data.before-restore-*.json`
  - 单文件可执行，不依赖目标机器安装 .NET 运行时

## 技术栈

- **C# / .NET 9 + WPF**（`InspirationManager/`）
- **Inno Setup 6** 生成中文安装向导（`installer/installer.iss`）
- **Markdig**（MIT）解析 Markdown，渲染为 WPF `FlowDocument`；其余仅使用 .NET 内置库（`System.Text.Json` 等）

## 项目结构

```
InspirationManager/
├── InspirationManager.csproj
├── App.xaml / App.xaml.cs
├── MainWindow.xaml / MainWindow.xaml.cs     # 主窗口：导航、列表、详情编辑、自动保存
├── Models/Item.cs, AppData.cs               # 数据模型（字段名与旧版 data.json 一致）
├── Services/Store.cs                        # 存储层：读写、校验、备份、恢复、导出
├── Services/DailyReview.cs                  # 每日回顾：按日期种子打乱条目
├── Services/MarkdownRenderer.cs             # Markdown → FlowDocument 渲染 & 去标记摘要
├── ViewModels/ItemVm.cs                     # 列表卡片视图模型
├── Views/BinWindow.xaml(.cs)                # 回收站
├── Views/BackupWindow.xaml(.cs)             # 从备份恢复
├── Themes/Theme.xaml                        # 浅色纸感主题（配色、控件样式）
└── Assets/icon.ico, icon.png                # 应用图标
installer/
├── installer.iss                            # Inno Setup 安装脚本
└── ChineseSimplified.isl                    # Inno Setup 官方简体中文语言包
build.ps1                                    # 一键发布 + 打包安装版
```

## 构建与运行

### 环境要求

- .NET SDK 9（`winget install Microsoft.DotNet.SDK.9`）
- Inno Setup 6（`winget install JRSoftware.InnoSetup`，仅打包安装版时需要）

### 开发运行

```powershell
cd InspirationManager
dotnet run
```

### 打包安装版

```powershell
# 在仓库根目录执行
.\build.ps1
```

产物：`dist\灵感管理-0.2.0-安装版.exe`（约 58 MB，自包含，双击进入安装向导，支持选择安装目录、桌面快捷方式、卸载）。

> 构建脚本首次运行时 `installer.iss` 需保存为 UTF-8 with BOM。
> 应用未做代码签名，安装时 Windows 可能弹出蓝色「Windows 已保护你的电脑」警告（SmartScreen），点击「更多信息 → 仍要运行」即可继续安装；这是未购买代码签名证书的正常提示，并非安装包损坏。

## 数据存储

数据保存在（与旧版共用）：

```
%APPDATA%\灵感管理\
├── data.json                    # 全部条目（单文件 JSON）
├── data.prev.json               # 上一次成功写入的快照
├── data.before-restore-*.json   # 从备份恢复前的当前数据快照
├── data.corrupt-*.json          # 无法读取的数据文件（保留现场）
└── backups\                     # 自动备份（data-YYYYMMDD-HHmmss.json，最多 20 份）
```

卸载应用时，卸载向导会弹出「同时删除用户数据」选项（默认**不勾选**）：不勾选则保留数据，重新安装后可继续使用；勾选后会一并删除 `%APPDATA%\灵感管理` 整个文件夹（含备份），并清理本应用在系统缓存与注册表中的使用痕迹（MuiCache、FeatureUsage、AppCompatFlags 条目和 `%TEMP%\.net\InspirationManager` 解压缓存），卸载后不留痕迹。静默卸载可加 `/DELETEDATA` 参数触发同样的清理。
开发 / 自动化测试时可用环境变量 `IM_USER_DATA_DIR` 指定隔离的数据目录。

## 后续计划

- 快速记录（全局快捷键 + 托盘迷你输入窗）
- 状态 / 进度 / 截止日期，回顾队列
- 条目「升格」（灵感直接提升为计划/方案/项目）
- 模板与 Checklist、批量编辑、键盘导航

## License

MIT
