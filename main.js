// 主进程：窗口管理、数据读写、备份 / 恢复 / 导出、IPC 接口
const { app, BrowserWindow, ipcMain, shell, dialog } = require('electron');
const path = require('path');
const fs = require('fs');
const crypto = require('crypto');

// 开发 / 自动化测试时可用环境变量隔离数据目录（打包后的正式应用不生效）
if (!app.isPackaged && process.env.IM_USER_DATA_DIR) {
  app.setPath('userData', process.env.IM_USER_DATA_DIR);
}

// ---------- 常量与工具 ----------

const ITEM_TYPES = ['inspiration', 'plan', 'solution', 'project'];
const TYPE_INDEX = Object.fromEntries(ITEM_TYPES.map((t, i) => [t, i]));
const MAX_TITLE = 200;
const MAX_CONTENT = 200000;
const MAX_TAGS = 50;
const MAX_TAG_LEN = 30;

const dataFile = () => path.join(app.getPath('userData'), 'data.json');
const prevFile = () => path.join(app.getPath('userData'), 'data.prev.json');
const backupDir = () => path.join(app.getPath('userData'), 'backups');
const BACKUP_RE = /^data-\d{8}-\d{6}\.json$/;

const emptyData = () => ({ version: 1, items: [] });
const isPlainObject = (v) => v !== null && typeof v === 'object' && !Array.isArray(v);

// 时间戳：YYYYMMDD-HHmmss（备份文件名用）
function timestamp() {
  const d = new Date();
  const p = (n) => String(n).padStart(2, '0');
  return `${d.getFullYear()}${p(d.getMonth() + 1)}${p(d.getDate())}-${p(d.getHours())}${p(d.getMinutes())}${p(d.getSeconds())}`;
}

function checkLen(value, max, label) {
  if (value.length > max) throw new Error(`${label}过长（最多 ${max} 个字符）`);
  return value;
}

// 写入时的严格标签校验：去空白、去重、限制数量和长度
function normalizeTags(value) {
  const out = [];
  for (const raw of value) {
    if (typeof raw !== 'string') continue;
    const t = raw.trim();
    if (!t) continue;
    if (t.length > MAX_TAG_LEN) throw new Error(`标签过长（最多 ${MAX_TAG_LEN} 个字符）`);
    if (!out.includes(t)) out.push(t);
    if (out.length > MAX_TAGS) throw new Error(`标签过多（最多 ${MAX_TAGS} 个）`);
  }
  return out;
}

// ---------- 数据校验 ----------

// 加载时的自愈式校验：修复无效字段和断链、拆环，不丢条目，返回修复后的数据与问题列表
function normalizeData(raw) {
  if (!isPlainObject(raw) || !Array.isArray(raw.items)) {
    throw new Error('数据格式无效');
  }
  const issues = [];
  const seenIds = new Set();
  const now = new Date().toISOString();
  const items = [];

  for (const rawItem of raw.items) {
    if (!isPlainObject(rawItem)) {
      issues.push('跳过非对象条目');
      continue;
    }
    let id = typeof rawItem.id === 'string' && rawItem.id ? rawItem.id : null;
    if (!id || seenIds.has(id)) {
      id = crypto.randomUUID();
      issues.push('修复缺失或重复的条目 ID');
    }
    seenIds.add(id);

    if (rawItem.type !== undefined && !ITEM_TYPES.includes(rawItem.type)) {
      issues.push('修复无效的条目类型');
    }

    const tags = [];
    if (Array.isArray(rawItem.tags)) {
      for (const rawTag of rawItem.tags) {
        if (typeof rawTag !== 'string') continue;
        const t = rawTag.trim();
        if (!t || t.length > MAX_TAG_LEN || tags.includes(t)) continue;
        if (tags.length >= MAX_TAGS) break;
        tags.push(t);
      }
    }

    items.push({
      id,
      type: ITEM_TYPES.includes(rawItem.type) ? rawItem.type : 'inspiration',
      title: typeof rawItem.title === 'string' ? rawItem.title.slice(0, MAX_TITLE) : '',
      content: typeof rawItem.content === 'string' ? rawItem.content.slice(0, MAX_CONTENT) : '',
      importance: Number.isInteger(rawItem.importance) ? Math.min(5, Math.max(0, rawItem.importance)) : 0,
      parentId: typeof rawItem.parentId === 'string' && rawItem.parentId ? rawItem.parentId : null,
      tags,
      createdAt: typeof rawItem.createdAt === 'string' && rawItem.createdAt ? rawItem.createdAt : now,
      updatedAt: typeof rawItem.updatedAt === 'string' && rawItem.updatedAt ? rawItem.updatedAt : now,
      trashedAt: typeof rawItem.trashedAt === 'string' && rawItem.trashedAt ? rawItem.trashedAt : null
    });
  }

  const byId = new Map(items.map((i) => [i.id, i]));

  // 修复无效的父级引用与不符合层级方向的父子关系
  for (const item of items) {
    if (item.parentId === null) continue;
    const parent = byId.get(item.parentId);
    if (!parent || item.parentId === item.id) {
      item.parentId = null;
      issues.push('移除无效的父级引用');
    } else if (TYPE_INDEX[parent.type] >= TYPE_INDEX[item.type]) {
      item.parentId = null;
      issues.push('移除不符合层级方向的父子关系');
    }
  }

  // 拆环：沿父级链走，回到正在访问的节点就断开该节点的父级
  const state = new Map(); // 1 = 正在访问，2 = 已完成
  const visit = (item) => {
    if (state.get(item.id) === 2) return;
    if (state.get(item.id) === 1) {
      item.parentId = null;
      issues.push('移除循环的父子关系');
      state.set(item.id, 2);
      return;
    }
    state.set(item.id, 1);
    const parent = item.parentId ? byId.get(item.parentId) : null;
    if (parent) visit(parent);
    state.set(item.id, 2);
  };
  items.forEach(visit);

  return { data: { version: 1, items }, issues };
}

// 写入时的层级校验：父级存在且可见、类型只能向下、不能成环
function validateHierarchy(items, item, parentId, newType) {
  if (parentId) {
    const parent = items.find((i) => i.id === parentId);
    if (!parent) throw new Error('父条目不存在');
    if (parent.trashedAt) throw new Error('父条目在回收站中，不能在其下创建或移动条目');
    if (TYPE_INDEX[parent.type] >= TYPE_INDEX[newType]) {
      throw new Error('只能派生出更下一级的类型');
    }
    // 从新父级向上走，若经过自己则说明会形成环
    let cur = parent;
    const seen = new Set();
    while (cur) {
      if (cur.id === item.id) throw new Error('不能把条目挂到自己的下级');
      if (seen.has(cur.id)) break;
      seen.add(cur.id);
      cur = cur.parentId ? items.find((i) => i.id === cur.parentId) : null;
    }
  }
  for (const child of items) {
    if (child.parentId === item.id && TYPE_INDEX[newType] >= TYPE_INDEX[child.type]) {
      throw new Error('该条目下有更下级的派生条目，不能改为这个类型');
    }
  }
}

// ---------- 备份 ----------

function listBackupNames() {
  const dir = backupDir();
  if (!fs.existsSync(dir)) return [];
  return fs.readdirSync(dir).filter((f) => BACKUP_RE.test(f)).sort().reverse();
}

// 启动 / 写入前检查：距上次备份超过 24 小时才备份，最多保留 20 份
function backupIfNeeded() {
  const dir = backupDir();
  fs.mkdirSync(dir, { recursive: true });
  const file = dataFile();
  if (!fs.existsSync(file)) return;

  // 损坏的文件不进入备份，避免污染可恢复的备份列表
  try {
    JSON.parse(fs.readFileSync(file, 'utf8'));
  } catch (e) {
    return;
  }

  const backups = listBackupNames(); // 新 → 旧
  const newest = backups[0];
  let need = true;
  if (newest) {
    const m = newest.match(/^data-(\d{4})(\d{2})(\d{2})-(\d{2})(\d{2})(\d{2})\.json$/);
    if (m) {
      const t = new Date(
        parseInt(m[1], 10), parseInt(m[2], 10) - 1, parseInt(m[3], 10),
        parseInt(m[4], 10), parseInt(m[5], 10), parseInt(m[6], 10)
      );
      need = Date.now() - t.getTime() > 24 * 60 * 60 * 1000;
    }
  }
  if (!need) return;

  fs.copyFileSync(file, path.join(dir, `data-${timestamp()}.json`));
  // 只保留最近 20 份
  const all = listBackupNames();
  while (all.length > 20) {
    fs.rmSync(path.join(dir, all.pop()));
  }
}

// ---------- 数据读写 ----------

function persist(data) {
  const file = dataFile();
  fs.mkdirSync(path.dirname(file), { recursive: true });
  backupIfNeeded(); // 写入前顺带检查每日备份

  // 保留上一份可用数据，防止逻辑错误直接覆盖
  try {
    if (fs.existsSync(file)) fs.copyFileSync(file, prevFile());
  } catch (e) { /* 快照失败不阻塞保存 */ }

  // 原子写入：先写临时文件，再重命名覆盖，防止写一半损坏
  const text = JSON.stringify(data, null, 2);
  const tmp = `${file}.tmp`;
  fs.writeFileSync(tmp, text, 'utf8');
  fs.renameSync(tmp, file);
}

// 读取数据并返回 { data, notice }
// notice.type: 'corrupt'（文件损坏已挪走）| 'repaired'（已自动修复异常）| null
function readData() {
  const file = dataFile();
  let text;
  try {
    text = fs.readFileSync(file, 'utf8');
  } catch (err) {
    if (err.code === 'ENOENT') return { data: emptyData(), notice: null };
    return {
      data: emptyData(),
      notice: { type: 'corrupt', message: `无法读取数据文件（${err.message}），请检查数据文件夹`, corruptFile: null, latestBackup: listBackupNames()[0] || null }
    };
  }

  try {
    const { data, issues } = normalizeData(JSON.parse(text));
    if (issues.length > 0) {
      persist(data); // 修复结果落盘，避免每次加载重复报错
      return {
        data,
        notice: { type: 'repaired', message: `检测到 ${issues.length} 处数据异常，已自动修复`, corruptFile: null, latestBackup: null }
      };
    }
    return { data, notice: null };
  } catch (err) {
    // 文件损坏：挪走保留现场，不覆盖原始文件
    const corruptName = `data.corrupt-${timestamp()}.json`;
    let moved = true;
    try {
      fs.renameSync(file, path.join(path.dirname(file), corruptName));
    } catch (e) {
      moved = false;
    }
    const latestBackup = listBackupNames()[0] || null;
    return {
      data: emptyData(),
      notice: {
        type: 'corrupt',
        corruptFile: moved ? corruptName : null,
        latestBackup,
        message: moved
          ? `数据文件无法读取（${err.message}），已保留为 ${corruptName}${latestBackup ? `，可恢复最近备份 ${latestBackup}` : ''}`
          : `数据文件无法读取（${err.message}），且无法移走原文件`
      }
    };
  }
}

// ---------- IPC 数据接口 ----------

ipcMain.handle('data:load', () => readData());

// 新建或更新一个条目：有 id = 更新（必须已存在）；无 id = 新建
ipcMain.handle('data:saveItem', (event, input) => {
  if (!isPlainObject(input)) throw new Error('参数无效');
  const { data } = readData();
  const now = new Date().toISOString();

  if (input.id) {
    const item = data.items.find((i) => i.id === input.id);
    if (!item) throw new Error('条目不存在或已被彻底删除');
    if (item.trashedAt) throw new Error('回收站中的条目不能直接编辑，请先恢复');

    const newType = ITEM_TYPES.includes(input.type) ? input.type : item.type;
    let newParentId = item.parentId;
    if (input.parentId === null || typeof input.parentId === 'string') {
      newParentId = input.parentId || null;
    }
    if (newType !== item.type || newParentId !== item.parentId) {
      validateHierarchy(data.items, item, newParentId, newType);
    }

    if (typeof input.title === 'string') item.title = checkLen(input.title, MAX_TITLE, '标题');
    if (typeof input.content === 'string') item.content = checkLen(input.content, MAX_CONTENT, '内容');
    if (ITEM_TYPES.includes(input.type)) item.type = newType;
    if (Number.isInteger(input.importance)) item.importance = Math.min(5, Math.max(0, input.importance));
    if (Array.isArray(input.tags)) item.tags = normalizeTags(input.tags);
    item.parentId = newParentId;
    item.updatedAt = now;

    persist(data);
    return item;
  }

  const type = ITEM_TYPES.includes(input.type) ? input.type : 'inspiration';
  const parentId = typeof input.parentId === 'string' && input.parentId ? input.parentId : null;
  const item = {
    id: crypto.randomUUID(),
    type,
    title: '',
    content: '',
    importance: 0,
    parentId,
    tags: [],
    createdAt: now,
    updatedAt: now,
    trashedAt: null
  };
  if (typeof input.title === 'string') item.title = checkLen(input.title, MAX_TITLE, '标题');
  if (typeof input.content === 'string') item.content = checkLen(input.content, MAX_CONTENT, '内容');
  if (Number.isInteger(input.importance)) item.importance = Math.min(5, Math.max(0, input.importance));
  if (Array.isArray(input.tags)) item.tags = normalizeTags(input.tags);
  validateHierarchy(data.items, item, parentId, type);

  data.items.push(item);
  persist(data);
  return item;
});

// 批量更新：一次 IPC、一次校验、一次落盘；要么全部成功，要么全部失败
ipcMain.handle('data:updateMany', (event, payload) => {
  if (!isPlainObject(payload) || !Array.isArray(payload.ids) || payload.ids.length === 0) {
    throw new Error('参数无效');
  }
  const changes = isPlainObject(payload.changes) ? payload.changes : {};
  const { data } = readData();

  const targets = [];
  for (const id of payload.ids) {
    const item = data.items.find((i) => i.id === id);
    if (!item) throw new Error('选中的条目不存在');
    if (item.trashedAt) throw new Error('选中的条目已在回收站中');
    if (!targets.includes(item)) targets.push(item);
  }

  const hasImportance = Object.prototype.hasOwnProperty.call(changes, 'importance');
  if (hasImportance && !Number.isInteger(changes.importance)) throw new Error('星级无效');
  const importance = hasImportance ? Math.min(5, Math.max(0, changes.importance)) : null;

  let addTag = null;
  if (Object.prototype.hasOwnProperty.call(changes, 'addTag')) {
    if (typeof changes.addTag !== 'string') throw new Error('标签无效');
    addTag = changes.addTag.trim();
    if (!addTag) throw new Error('标签不能为空');
    if (addTag.length > MAX_TAG_LEN) throw new Error(`标签过长（最多 ${MAX_TAG_LEN} 个字符）`);
  }
  const removeTag = typeof changes.removeTag === 'string' ? changes.removeTag : null;

  // 先把所有条目的新值算好并校验，确认无误再统一应用
  const updates = targets.map((item) => {
    let tags = item.tags;
    if (removeTag !== null) tags = tags.filter((t) => t !== removeTag);
    if (addTag !== null && !tags.includes(addTag)) {
      if (tags.length >= MAX_TAGS) throw new Error(`标签过多（最多 ${MAX_TAGS} 个）`);
      tags = [...tags, addTag];
    }
    return { item, tags };
  });

  const now = new Date().toISOString();
  for (const { item, tags } of updates) {
    if (hasImportance) item.importance = importance;
    item.tags = tags;
    item.updatedAt = now;
  }

  persist(data);
  return targets.length;
});

// 移入回收站
ipcMain.handle('data:trashItem', (event, id) => {
  const { data } = readData();
  const item = data.items.find((i) => i.id === id);
  if (!item || item.trashedAt) return null;
  item.trashedAt = new Date().toISOString();
  item.updatedAt = item.trashedAt;
  persist(data);
  return item;
});

// 从回收站恢复
ipcMain.handle('data:restoreItem', (event, id) => {
  const { data } = readData();
  const item = data.items.find((i) => i.id === id);
  if (!item || !item.trashedAt) return null;
  item.trashedAt = null;
  item.updatedAt = new Date().toISOString();
  persist(data);
  return item;
});

// 彻底删除（只允许删除回收站中的条目，防止误删正常数据）
ipcMain.handle('data:purgeItem', (event, id) => {
  const { data } = readData();
  const idx = data.items.findIndex((i) => i.id === id);
  if (idx === -1 || !data.items[idx].trashedAt) return null;
  const [removed] = data.items.splice(idx, 1);
  // 断开仍指向被删条目的子条目，避免留下悬空引用
  for (const other of data.items) {
    if (other.parentId === removed.id) other.parentId = null;
  }
  persist(data);
  return removed;
});

// 导出全部数据（另存为 JSON 文件）
ipcMain.handle('data:export', async () => {
  const { data } = readData();
  const win = BrowserWindow.getFocusedWindow();
  const options = {
    title: '导出数据',
    defaultPath: `灵感管理-导出-${timestamp()}.json`,
    filters: [{ name: 'JSON 文件', extensions: ['json'] }]
  };
  const result = win ? await dialog.showSaveDialog(win, options) : await dialog.showSaveDialog(options);
  if (result.canceled || !result.filePath) return { ok: false, canceled: true };
  fs.writeFileSync(result.filePath, JSON.stringify(data, null, 2), 'utf8');
  return { ok: true, path: result.filePath };
});

// ---------- 备份恢复接口 ----------

ipcMain.handle('backups:list', () => {
  return listBackupNames().map((name) => {
    const full = path.join(backupDir(), name);
    const stat = fs.statSync(full);
    return { name, size: stat.size, mtime: stat.mtime.toISOString() };
  });
});

ipcMain.handle('backups:restore', (event, name) => {
  if (typeof name !== 'string' || !BACKUP_RE.test(name)) throw new Error('无效的备份文件名');
  const file = path.join(backupDir(), name);
  if (!fs.existsSync(file)) throw new Error('备份文件不存在');
  let normalized;
  try {
    normalized = normalizeData(JSON.parse(fs.readFileSync(file, 'utf8')));
  } catch (err) {
    throw new Error('备份文件已损坏，无法恢复');
  }
  // 恢复前把当前数据另存一份，万一恢复错了还能找回
  try {
    if (fs.existsSync(dataFile())) {
      fs.copyFileSync(dataFile(), path.join(path.dirname(dataFile()), `data.before-restore-${timestamp()}.json`));
    }
  } catch (e) { /* 快照失败不阻塞恢复 */ }
  persist(normalized.data);
  return true;
});

// 打开数据文件夹
ipcMain.handle('app:openDataFolder', () => shell.openPath(app.getPath('userData')));

// ---------- 窗口 ----------

let mainWindow = null;
const closableWindows = new WeakSet();

// 渲染进程完成未保存内容落盘后，通知主进程真正关闭窗口
ipcMain.on('app:confirmClose', (event) => {
  const win = BrowserWindow.fromWebContents(event.sender);
  if (!win) return;
  closableWindows.add(win);
  win.close();
});

function createWindow() {
  const win = new BrowserWindow({
    width: 1100,
    height: 720,
    title: '灵感管理',
    webPreferences: {
      preload: path.join(__dirname, 'preload.js'),
      contextIsolation: true,
      nodeIntegration: false
    }
  });
  mainWindow = win;
  win.loadFile(path.join(__dirname, 'renderer', 'index.html'));

  // 关闭前先让渲染进程保存草稿，避免未保存的编辑丢失
  win.on('close', (e) => {
    if (closableWindows.has(win)) return;
    e.preventDefault();
    win.webContents.send('app:requestClose');
  });
  win.on('closed', () => {
    if (mainWindow === win) mainWindow = null;
  });
}

// 单实例锁：避免两个进程同时读写同一份 data.json
const gotLock = app.requestSingleInstanceLock();
if (!gotLock) {
  app.quit();
} else {
  app.on('second-instance', () => {
    if (mainWindow) {
      if (mainWindow.isMinimized()) mainWindow.restore();
      mainWindow.show();
      mainWindow.focus();
    }
  });

  app.whenReady().then(() => {
    try {
      backupIfNeeded(); // 启动时检查是否需要备份数据
    } catch (e) { /* 备份失败不阻塞启动 */ }
    createWindow();

    // 应用长时间运行时也定时检查每日备份
    const timer = setInterval(() => {
      try { backupIfNeeded(); } catch (e) { /* 忽略 */ }
    }, 30 * 60 * 1000);
    timer.unref();

    app.on('activate', () => {
      // macOS 上点击 Dock 图标且无窗口时重新创建窗口
      if (BrowserWindow.getAllWindows().length === 0) createWindow();
    });
  });

  app.on('window-all-closed', () => {
    // Windows/Linux：所有窗口关闭即退出应用
    if (process.platform !== 'darwin') app.quit();
  });
}
