# 灵感管理（Inspiration Manager）

一款本地优先的 Windows 桌面应用：随手记录灵感，并把它们逐步孵化成**计划**、**方案**、**项目**。

- 数据全部保存在本机，无网络依赖
- 四层孵化链路：灵感 → 计划 → 方案 → 项目，可逐级或跳级派生
- 自动保存 + 自动备份 + 回收站，误删可找回

> **v0.2.0 已用 C# / WPF 重写**（原 Electron 版本保留在仓库根目录作为参考，不再维护）。
> 新版直接读写旧版 `%APPDATA%\灵感管理\data.json`，老数据无需迁移。

## 核心概念

| 类型 | 说明 | 可派生为 |
| ---- | ---- | -------- |
| 灵感 | 一闪而过的想法 | 计划 / 方案 / 项目 |
| 计划 | 把灵感落成可执行的安排 | 方案 / 项目 |
| 方案 | 具体怎么做 | 项目 |
| 项目 | 正在推进的事 | — |

## 功能特性（v0.2.0 垂直切片）

- **三栏布局**：左侧导航（全部 / 按类型 / 按标签 / 回收站），中间条目卡片列表，右侧详情编辑（类型切换、面包屑、星级、标签、派生下级）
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
- 无第三方 NuGet 依赖，仅使用 .NET 内置的 `System.Text.Json`

## 项目结构

```
InspirationManager/
├── InspirationManager.csproj
├── App.xaml / App.xaml.cs
├── MainWindow.xaml / MainWindow.xaml.cs     # 主窗口：导航、列表、详情编辑、自动保存
├── Models/Item.cs, AppData.cs               # 数据模型（字段名与旧版 data.json 一致）
├── Services/Store.cs                        # 存储层：读写、校验、备份、恢复、导出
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

仓库根目录下的 `main.js` / `preload.js` / `renderer/` / `package.json` 是已弃用的 Electron 旧版实现，仅供参考。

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
> 应用未做代码签名，SmartScreen 首次运行可能提示「更多信息 → 仍要运行」。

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

卸载应用**不会删除数据**，重新安装后可继续使用；如需彻底清除请手动删除该文件夹。
开发 / 自动化测试时可用环境变量 `IM_USER_DATA_DIR` 指定隔离的数据目录。

## 后续计划

- 快速记录（全局快捷键 + 托盘迷你输入窗）
- 状态 / 进度 / 截止日期，回顾队列
- 条目「升格」（灵感直接提升为计划/方案/项目）
- 模板与 Checklist、批量编辑、键盘导航

## License

MIT
