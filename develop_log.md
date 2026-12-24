# 开发日志

> 灵感管理软件（inspiration-manager）
> 开发原则：小步推进，每完成一个阶段停下来请用户测试确认，再进入下一阶段。

## 待办

- [x] 阶段 3：五档星级 + 标签 + 全文搜索筛选
- [x] 阶段 4：回收站视图（恢复 / 彻底删除）+ 打开数据文件夹入口
- [ ] 阶段 5：全局快捷键 Ctrl+Alt+I 速记小窗口（**暂停**：用户决定暂不执行）
- [ ] 阶段 6：electron-builder 打包便携版 exe

## 进行中

- 阶段 6：electron-builder 打包便携版 exe（用户直接要求执行，跳过多选功能的独立验收，合并到 exe 验收）

## 已完成

- [2026-09-24] 阶段 0：项目初始化完成，**用户验收通过**（窗口正常打开）—— DEVLOG.md 创建；Node.js v24.21.0 已装（C:\Program Files\nodejs）；npm init + Electron 44.4.5 安装成功（国内镜像 5 秒）。
- [2026-09-24] 阶段 1：数据层完成，**用户验收通过**（保存 2 条 → 重启 → 数据仍在；首份自动备份 data-20260924-141558.json 自动生成）。数据目录：C:\Users\32051\AppData\Roaming\灵感管理\。
- [2026-09-24] 阶段 2：主界面完成，**用户验收通过**（新建/编辑/删除/派生下级均正常，含跳级派生）。期间修复派生按钮未绑定事件的 Bug，并按用户反馈调整主题（深青 #0D9488、高对比、圆角）。
- [2026-09-24] 阶段 3：星级 + 标签 + 搜索筛选完成，**用户验收通过**（4 星标定、搜索、类型/星级筛选正常；标签首次测试未生效 → 加「添加」按钮 + 输入法回车兼容修复，复测通过）。
- [2026-09-24] 阶段 4：回收站 + 打开数据文件夹完成，**用户验收通过**（回收站列表/恢复/彻底删除两次确认/数据文件夹入口全流程正常）。用户同时宣布**基础开发结束**，阶段 5、6 暂停。
- [2026-09-24] 界面优化①：回收站模式独立「🏠 主界面」返回按钮 + 深青色配色（cyan #0E7490）完成，用户接受；随后要求主界面按钮常驻、与回收站/数据文件夹同级 → 见界面优化②。
- [2026-09-24] 界面优化②：多选批量编辑（树节点复选框、统一星级/标签、只作用于选中项本身）+ 三个视图按钮同级常驻，用户回复「成功」并直接要求进入阶段 6 打包（多选功能合并在 exe 中验收）。
- [2026-09-24] 阶段 6：便携版 exe 打包**成功**（electron-builder 26.15.3 → dist\灵感管理-0.1.0-便携版.exe，约 100MB，构建退出码 0），待用户双击验收。

## 决策记录

- 2026-09-24：需求确认 —— 技术栈 Electron + 原生 HTML/CSS/JS（无框架、无打包器）；层级一对多树形（灵感→计划→方案→项目）；允许跳级派生 + 独立创建；五档星级；删除进回收站；数据存单个 JSON 文件 + 自动备份；加分功能：全局快捷键速记、标签分类；界面淡青色、中文。
- 2026-09-24：开发方式 —— 小步推进，每阶段完成后停下请用户测试确认再继续；所有事项及时记录在本日志。
- 2026-09-24：应用名暂定"灵感管理"（package 名 inspiration-manager），随时可改。
- 2026-09-24：默认全局快捷键 Ctrl+Alt+I（Alt+空格被 Windows 系统菜单占用）；如冲突改 Ctrl+Alt+L。
- 2026-09-24：环境排查 —— 开发工具终端环境中存在 `ELECTRON_RUN_AS_NODE=1`（非系统级/用户级，仅当前进程环境），会导致 electron.exe 以 Node 模式运行、窗口打不开。启动命令需加 `env -u ELECTRON_RUN_AS_NODE` 剔除。用户自己的终端不受影响。
- 2026-09-24：npm 镜像 —— 项目 .npmrc 配置 `registry.npmmirror.com` 与 `electron_mirror`，Electron 44.4.5 下载仅 5 秒。npm 对 `electron_mirror` 有无害警告，保留。
- 2026-09-24：运维经验 —— 停止应用时 TaskStop 只杀 npm 外壳，Electron 子进程会残留。正确做法：`taskkill //F //IM electron.exe`（或按 PID 杀）。
- 2026-09-24：阶段 1 实现 —— 数据层完成：data.json 原子写（tmp+rename）、文件损坏自动挪走保留现场、启动时超 24h 自动备份到 backups\（保留 20 份）、IPC data:load / data:saveItem（白名单字段校验）、preload contextBridge 暴露 api。
- 2026-09-24：**用户设计反馈** —— 青色加深、对比度加大、适当圆角。已调整：主色 #26A69A → #0D9488；背景 #F2FAFA → #E7F4F4；文字加深至 #1B2E2E；按钮/输入框/下拉菜单/树行圆角 6-8px → 8-14px；各层级徽标配色饱和度提高。
- 2026-09-24：**Bug 修复** —— 「派生下级」按钮点击无反应：btnDerive 没有绑定打开下拉菜单的事件（只绑定了 btnNew）。补上 `toggleDropdown('deriveMenu')` 一行修复。教训：每个下拉按钮都要检查是否绑定了打开事件。
- 2026-09-24：**Bug 修复（阶段 3）** —— 用户反馈：标签输入后在「标签筛选」菜单中找不到。排查 data.json：没有任何条目保存过 tags，保存从未触发。原因：标签此前只能靠输入框回车提交——中文输入法候选确认时按的回车会被吞（isComposing），或用户输入后没按回车。修复：① 新增「添加」按钮（点击必生效）；② 回车事件忽略输入法组合中的回车。教训：中文输入场景不能只依赖回车提交，必须有按钮兜底。
- 2026-09-24：阶段 4 实现 —— 回收站：顶栏「回收站(N)」按钮切换视图（高亮 + 数量角标），列表按删除时间倒序平铺；详情只读展示 + 「恢复」/「彻底删除」（两次确认）；恢复后自动切回主视图、展开父级并选中该条目；主进程 purgeItem 只允许删除回收站中的条目（防误删正常数据）；「📁 数据文件夹」用 shell.openPath 打开。决策：回收站模式下禁用搜索/筛选按钮（回收站列表不参与筛选，避免困惑）。
- 2026-09-24：**用户决策** —— 基础开发结束，阶段 5（全局快捷键速记）、阶段 6（打包 exe）暂停，待以后需要时再做。
- 2026-09-24：**用户反馈** —— ① 回收站返回主界面不能只靠再点一次回收站按钮 → 新增「🏠 主界面」按钮，仅在回收站模式下显示（同时新建条目时自动切回主视图）；② 配色改为青色系且再深一点 → 主色 teal #0D9488 → cyan #0E7490、强调深青 #0A5C75、背景 #DFF0F5，焦点光环/筛选高亮/徽标同步更新。
- 2026-09-24：**用户反馈（界面优化②）** —— ① 新增多选批量编辑：树节点加复选框，多选后统一编辑星级与标签；只作用于选中项本身，不影响其子级。实现：批量星级 = 所有选中项统一设置（点同一颗星取消，星级不一致时点几星统一设为几星）；批量标签 = 芯片显示所有选中项共有的标签（× 统一移除）+ 输入框统一添加；回收站模式自动清空多选。② 主界面/回收站/数据文件夹三个按钮改为同级常驻，作为视图切换：主界面与回收站互斥高亮，数据文件夹为动作按钮。
- 2026-09-24：阶段 6 打包 —— electron-builder 26.15.3，目标 portable（免安装，双击即用）；应用图标用 PowerShell System.Drawing 程序化绘制（256×256：深青圆角 + 白色灯泡）；构建时用 npmmirror 镜像加速（ELECTRON_MIRROR + ELECTRON_BUILDER_BINARIES_MIRROR）；产物命名 `灵感管理-${version}-便携版.exe`；未做代码签名（Windows SmartScreen 首次运行可能提示，点「更多信息 → 仍要运行」即可）。

## 阶段 A：数据安全止血（2026-12-20）

- 目录统一：`index.html` / `styles.css` / `app.js` 移入 `renderer/`，与 `main.js` 的 `loadFile` 和 `package.json` 的 `build.files` 对齐；补齐 `assets/icon.png`（Node 脚本生成）与 `.npmrc`。修复原快照「开发启动与打包都找不到页面」的问题。
- 自动保存：标题/正文输入防抖 400ms 自动保存，失焦、切换条目、新建/派生/进入回收站/关窗前先落盘草稿；顶栏显示 编辑中/保存中/已保存/保存失败（可点击重试）；保留「保存」按钮与 Ctrl+S。草稿未保存时局部刷新（点星级、加删标签）不再冲掉输入框内容。
- 批量更新：新增 IPC `data:updateMany`，批量星级/加标签/移标签改为一次校验、一次落盘；任何条目校验失败则整批不生效。
- 主进程校验：`saveItem` 校验父级存在且不在回收站、类型只能向下、禁止自引用与成环、字段长度与标签数量；`purgeItem` 会断开指向被删条目的子引用。`loadData` 改为自愈式加载：修复无效父级、层级方向错误、循环引用、非法字段，并通过界面提示条告知用户。
- 并发与备份：增加 `requestSingleInstanceLock`；写入前保留 `data.prev.json`；每日备份在启动、写入前、每 30 分钟检查；新增 `backups:list` / `backups:restore`（恢复前自动另存 `data.before-restore-*.json`）、`data:export`；新增「⋯ → 从备份恢复 / 导出数据」入口与弹窗；数据损坏时界面明确提示并指向最近备份。
- 卸载策略：`deleteAppDataOnUninstall` 改为 `false`，卸载不再删除用户数据与备份；README 同步更新。
- 验证：数据层以模拟 Electron 的 Node 脚本测试 24 项全部通过（空加载、新建/更新、派生方向、成环、批量更新/删标签、回收站/恢复/彻底删除断链、自愈加载、损坏保留、备份恢复与非法文件名拦截）；`node --check` 全部通过。GUI 在本自动化环境中无法启动（electron.exe 返回退出码 3 / 0x80000003），`npm start` 与界面交互待用户本地验收。

## 重写：C# / WPF 版 v0.2.0（2026-12-20）

- 原因：重构后的 Electron 版在本机自动化环境中 `electron.exe` 启动即退出（退出码 3 / `0x80000003`，连 `--version` 都如此，经排查为运行时环境问题）；用户对第一版实现与视觉风格也不满意，决定更换技术栈。
- 选型：C# / .NET 9 + WPF（原生 Windows、启动快、单文件 exe 小、不依赖 Chromium），Inno Setup 6 生成中文安装向导（`installer/installer.iss`，含官方简体中文语言包）。产物 `dist/灵感管理-0.2.0-安装版.exe` 约 58MB，自包含 .NET 运行时，双击进入向导式安装。
- 新版结构：`InspirationManager/`（Models / Services / ViewModels / Views / Themes）；`Themes/Theme.xaml` 定义浅色纸感主题（米白底 `#FAF8F3`、墨色文字 `#2A2724`、墨绿强调 `#2E5A4B`、细线分隔、圆角卡片）。
- 功能（垂直切片）：三栏布局（导航 / 卡片列表 / 详情）；全部与四类型导航、标签导航；全文搜索；标题/正文 450ms 防抖自动保存 + 切换/关窗前落盘 + 保存状态；星级、标签增删；类型切换与面包屑；派生下级（可跳级）；回收站（恢复 / 二次确认彻底删除 / 断链）；每日自动备份、备份列表与恢复（恢复前另存 before-restore）；导出 JSON；数据损坏提示条与一键恢复；加载自愈校验与写入层级校验。数据层直接读写旧版 `%APPDATA%\灵感管理\data.json`，字段名兼容。
- 验证：`dotnet build` 0 警告 0 错误；用 WPF 探针实例化主窗口验证新建 / 输入 / 自动保存（`data.json` 中文不被转义、无多余字段）；UIA 截图确认界面渲染；静默安装到临时目录并成功启动安装版 exe；测试残留已清理。
- 环境：通过 winget 安装了 .NET SDK 9.0.321 与 Inno Setup 6.7.3。
- 后续：快速记录（全局快捷键 + 托盘）、状态/进度/截止日期、回顾队列、升格、模板、批量编辑、键盘导航。

## 卸载时同步清理数据（2026-12-21）

- 需求：卸载向导中增加「同时删除用户数据」选项，勾选后卸载干净无痕（含用户数据目录、备份、系统缓存与注册表中的使用痕迹）。
- 实现：
  - `installer/installer.iss` 新增 `[Code]` 段：在内置卸载确认框之后、进度页之前弹出自定义对话框（`CreateCustomForm` + `TNewCheckBox`），默认勾选「同时删除我的数据、备份与使用痕迹（不可恢复）」，取消对话框可中止卸载；所有文案走 `[CustomMessages]` 中英双语。
  - 勾选后清理：`%APPDATA%\灵感管理`（userappdata）、`%LOCALAPPDATA%\灵感管理`（如存在）、`%TEMP%\.net\InspirationManager`（单文件 .NET 解压缓存），以及 `MuiCache`、`Explorer\FeatureUsage\AppSwitched`、`AppCompatFlags\Compatibility Assistant\Store` / `Layers` 中指向 `{app}\InspirationManager.exe` 与 `unins000.exe` 的条目。
  - 静默卸载支持 `/DELETEDATA` 参数（无该参数时默认保留数据）。
  - 新增 `AppMutex=InspirationManager_SingleInstance_Mutex`，`App.xaml.cs` 启动时创建同名互斥量：卸载/安装时若应用仍在运行会提示先关闭，避免文件占用导致清理不完整。
- 验证（重新打包并覆盖安装后，用 UI 自动化真实操作）：
  - 卸载前：`%APPDATA%\灵感管理` 含 `data.json`（2 条测试条目）、`data.prev.json`、`backups\data-20261221-163704.json`；`%TEMP%\.net\InspirationManager` 缓存存在；MuiCache 有 2 条 `D:\灵感管理\InspirationManager.exe.*` 记录。
  - 应用运行时执行卸载：卸载程序弹出「灵感管理 当前正在运行」提示，点取消后正常退出（互斥检测生效）。
  - 路径 A（取消勾选保留数据）：卸载后安装目录、卸载注册表项、桌面与开始菜单快捷方式均已移除；`%APPDATA%\灵感管理` 的 3 个文件完整保留。
  - 路径 B（保持勾选删除数据）：卸载后数据目录、`.net` 缓存、MuiCache 条目、卸载注册表项、快捷方式全部不存在。

## 代码精简与性能优化（2026-12-21）

- 删除已弃用的 Electron 旧版：`main.js`、`preload.js`、`renderer/`、`package.json`、`package-lock.json`、`.npmrc`、`assets/`、`gen-icon.ps1`（约 2200 行），README 同步移除旧版说明。
- WPF 精简：删除冗余注释、合并重复逻辑（类型标签统一为 `ItemType.Label()`、回收站复用 `ItemVm`、移除未使用的 `UpdateMany` 与 `_binMode` 等）、样式去重（`Theme.xaml` 抽取 `NavItem` 样式）；安装脚本合并重复的目录/注册表清理段落。
- 性能优化：备份检查按时间缓存（距上次检查 24 小时内直接返回，不再每次自动保存都读取并反序列化 `data.json`）；备份文件名解析改用 `DateTime.TryParseExact`；标签计数改为单遍字典统计并复用已有行；列表复用 `ItemVm` 实例；搜索输入 120ms 防抖；星级控件复用。
- 验证：`dotnet build` 0 警告 0 错误；`build.ps1` 打包成功；UIA 自动化回归新建、编辑自动保存、标签、类型切换、回收站/备份窗口；基准测试 20 次连续 Persist 1268ms → ~500ms，100 次 SaveItem 4375ms → ~1500ms。

## 每日回顾（2026-12-21）

- 需求：在应用里加入「每日回顾」，像推荐页一样滚动展示之前写过的条目。方案经用户确认：中间栏列表顶部放一排可横向滑动的回顾卡片；按本地日期固定随机打乱（当天顺序固定、次日自动换一批）；滚动浏览 + 点击卡片在右侧打开详情；不记录已回顾状态，不改 `data.json` 结构。卡片加上按类型区分的浅色色块，比普通列表行更有视觉吸引力。
- 实现：
  - 新增 `Services/DailyReview.cs`：自写 LCG + Fisher–Yates 洗牌，种子取 `DateOnly.DayNumber`，跨进程结果一致。
  - `MainWindow.xaml` 中间栏改为 5 行，第 2 行新增 `ReviewPanel`：标题行（金点 +「每日回顾 · MM月dd日」+ 条数 + 左右翻看 `‹` `›`）+ 横向 `ScrollViewer`/`ItemsControl`；滚动条隐藏，鼠标滚轮转为横向滚动，`‹` `›` 每次滚动 214px。原有搜索、列表、计数行下移一行。
  - `Theme.xaml` 新增 8 个回顾色块资源（灵感 `#F8EEDA`/`#8A6518`、计划 `#E3EEE8`/`#2E5A4B`、方案 `#E4ECF3`/`#3F607C`、项目 `#F4E7DF`/`#8C5233`）和 `ReviewCard` 按钮样式（204×148 圆角 12，悬停柔和投影 + 上移 2px，按压回落，键盘焦点墨绿边框）。
  - 卡片内容复用 `ItemVm` 现有属性，新增 `ReviewTagsText` / `ReviewTagsVisibility` 显示 `#标签 +N`；`DataTemplate.Triggers` 按 `Source.Type` 切换色块底色和类型文字色。
  - `MainWindow.xaml.cs` 新增 `RefreshDailyReview()`（无条目时整块隐藏；复用 `_vms` 缓存）、`ReviewCard_Click`（打开详情并滚回顶部）、横向滚轮 / 翻看按钮处理；在 `RefreshAll`、`CommitDraft` 保存后、`SetImportance` 中刷新，窗口 `Activated` 时检测跨天自动换批。
- 验证：`dotnet build` 0 警告 0 错误；探针确认 `DailyReview.Pick` 同日结果一致、次日不同、数量等于输入；真实启动 Debug 版（`IM_USER_DATA_DIR` 指向临时演示数据）并用 UIA + 截图确认：6 条演示数据渲染出每天固定的 6 张卡片、四种类型色块颜色正确（暖金 / 青绿 / 雾蓝 / 陶土）、悬停上移与投影、点击卡片右侧显示对应条目、`›` 翻看生效、修改类型后对应卡片色块从暖金变陶土且位置不变、空数据时整块隐藏。
- 截图：`.preview/review/`（临时预览目录，可删）。
- 补充空状态：没有任何未删除条目时，回顾区不再整块隐藏，而是保留「每日回顾 · 日期」标题行并显示卡片式提示——无条目时「还没有可回顾的内容 / 试试点右上角「＋ 新建灵感」写一条吧，之后它会出现在这里」；仅有回收站条目时「没有可回顾的内容 / 条目都在回收站里，恢复后就会出现在这里」；有内容时恢复正常卡片条，翻看按钮与色块不显示在空状态中。已用空数据目录与仅含回收站条目的目录真实启动截图验证。

## Markdown 渲染（2026-12-21）

- 需求：详情页正文支持 Markdown 标记语言渲染，方便阅读排版。经用户确认：详情页支持渲染，列表卡片和每日回顾卡片摘要自动去标记；默认编辑模式，正文上方「编辑 / 预览」切换（`Ctrl+P`）；使用 Markdig（NuGet）解析。
- 实现：
  - `InspirationManager.csproj` 新增 `Markdig` 1.8.0 依赖（支持 CommonMark + 表格 / 任务列表 / 删除线 / 自动链接等扩展）。
  - 新增 `Services/MarkdownRenderer.cs`：
    - `ToFlowDocument(markdown, resources)` 遍历 Markdig AST 生成 WPF `FlowDocument`：标题（H1 22 / H2 18 / H3 15.5）、段落行高 22、粗体/斜体/删除线、行内代码（等宽 + 悬停底色）、代码块（圆角 `HoverBrush` 底 + 等宽字体 + 横向滚动）、有序/无序嵌套列表与任务列表（☑/☐）、引用（左侧 3px 竖线）、分隔线、链接（`Hyperlink` 仅允许 http/https/mailto 点击打开系统浏览器）、表格（WPF `Table`，表头加粗 + 细边框）、图片显示 `[alt]`、原始 HTML 按文本显示。
    - `StripMarkdown(markdown)` 提取纯文本供卡片摘要使用（标题、列表等标记全部去掉，链接保留文字、图片保留 `[alt]`）。
  - `ItemVm.ContentPreview` 改为 `Preview(MarkdownRenderer.StripMarkdown(Source.Content))`，列表和每日回顾卡片自动显示去标记摘要。
  - `MainWindow.xaml` 详情页新增编辑/预览分段按钮（`SegmentButton` `ToggleButton` 样式，选中态淡墨绿底 + 墨绿字 + 半粗）与 `MarkdownViewer`（`FlowDocumentScrollViewer`，隐藏工具栏）；`MainWindow.xaml.cs` 新增 `SetMarkdownPreview` / `SyncModeButtons`，预览前先 `CommitDraft`，切换条目自动回到编辑模式，`Ctrl+P` 切换。
  - `README.md` 功能特性、技术栈、项目结构同步更新。
- 验证：`dotnet build` 0 警告 0 错误；探针确认 `StripMarkdown` 去掉所有标记（标题 / 粗体 / 列表 / 任务 / 引用 / 链接 / 代码）；`ToFlowDocument` 生成 12 个块并渲染出标题、列表、代码块、引用、链接、表格截图确认样式正常；真实启动 Debug 版（临时演示数据）确认编辑/预览切换、选中态样式、「预览」时源码隐藏、点击「编辑」恢复、切换条目重置为编辑、空正文预览不崩、卡片摘要显示纯文本无标记。截图见 `.preview/review/8-markdown-edit.png`、`9-markdown-preview.png`、`10-markdown-preview-closeup.png`。
