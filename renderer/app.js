// 主界面逻辑：树形列表 + 详情编辑 + 星级/标签/搜索筛选（阶段 3）

const TYPE_INFO = {
  inspiration: { label: '灵感', icon: '💡' },
  plan: { label: '计划', icon: '📝' },
  solution: { label: '方案', icon: '🧩' },
  project: { label: '项目', icon: '🎯' }
};

// 每个层级可以派生到的下级层级（允许跳级，只向下）
const DERIVE_TARGETS = {
  inspiration: ['plan', 'solution', 'project'],
  plan: ['solution', 'project'],
  solution: ['project'],
  project: []
};

let data = null;
let selectedId = null;
const expanded = new Set(); // 展开的节点 id 集合（仅本次会话有效）

// 筛选状态
let searchQuery = '';
let typeFilter = null;    // null = 全部
let importanceFilter = 0; // 0 = 全部，N = N 星以上
const tagFilters = new Set();

let binMode = false; // 回收站模式
const multiSelect = new Set(); // 多选批量编辑的条目 id 集合

// 当前详情草稿（统一保存模型：标题/正文自动保存，星级/标签等操作先落盘草稿再执行）
let draft = { id: null, title: '', content: '', dirty: false };
let saveTimer = null;
let draftSavePromise = null;

// 数据加载时主进程返回的异常提示（损坏 / 已修复）
let notice = null;
let backupModalOpen = false;

const $ = (id) => document.getElementById(id);

// 当前可见的条目（不在回收站）
const visibleItems = () => data.items.filter((i) => !i.trashedAt);

// 回收站中的条目（按删除时间倒序）
const trashedItems = () =>
  data.items.filter((i) => i.trashedAt).sort((a, b) => b.trashedAt.localeCompare(a.trashedAt));

const byCreated = (a, b) => a.createdAt.localeCompare(b.createdAt);

const anyFilterActive = () =>
  searchQuery.trim() !== '' || typeFilter !== null || importanceFilter > 0 || tagFilters.size > 0;

async function refresh() {
  const res = await window.api.loadData();
  data = res.data;
  notice = res.notice || null;
  renderNotice();
  if (selectedId && !data.items.some((i) => i.id === selectedId)) selectedId = null;
  // 清理已不存在或已进回收站的选中项
  for (const id of [...multiSelect]) {
    if (!visibleItems().some((i) => i.id === id)) multiSelect.delete(id);
  }
  updateBinLabel();
  renderTree();
  renderDetail();
  renderBatchBar();
}

// ---------- 保存状态与草稿 ----------

function setSaveStatus(state, err) {
  const el = $('saveStatus');
  el.className = 'save-status';
  el.title = '';
  if (state === 'saving') {
    el.textContent = '保存中…';
    el.classList.add('status-saving');
  } else if (state === 'saved') {
    el.textContent = '已保存';
    el.classList.add('status-saved');
    el.title = `最近保存：${new Date().toLocaleTimeString('zh-CN')}`;
  } else if (state === 'dirty') {
    el.textContent = '编辑中…';
    el.classList.add('status-dirty');
  } else if (state === 'error') {
    el.textContent = '保存失败，点此重试';
    el.classList.add('status-error');
    el.title = err && err.message ? err.message : String(err);
  } else {
    el.textContent = '';
  }
}

function resetDraft(item) {
  draft = { id: item ? item.id : null, title: item ? item.title : '', content: item ? item.content : '', dirty: false };
}

function discardDraft() {
  if (saveTimer) { clearTimeout(saveTimer); saveTimer = null; }
  resetDraft(null);
}

function handleError(err) {
  alert(`操作失败：${err && err.message ? err.message : err}`);
}

// 输入时标记草稿变脏，并安排防抖保存
function markDirty() {
  if (!selectedId) return;
  draft.id = selectedId;
  draft.title = $('titleInput').value;
  draft.content = $('contentInput').value;
  draft.dirty = true;
  setSaveStatus('dirty');
  if (saveTimer) clearTimeout(saveTimer);
  saveTimer = setTimeout(() => { commitDraft(); }, 400);
}

// 落盘草稿：同一时间只允许一个保存在途；保存期间的新输入会在本轮结束后再保存
async function commitDraft() {
  if (saveTimer) { clearTimeout(saveTimer); saveTimer = null; }
  if (draftSavePromise) await draftSavePromise;
  if (!draft.dirty || !draft.id) return true;

  const { id, title, content } = draft;
  setSaveStatus('saving');

  const task = (async () => {
    try {
      await window.api.saveItem({ id, title, content });
      // 保存期间没有新输入时，草稿才算干净；否则等下一次保存
      if (draft.id === id && draft.title === title && draft.content === content) {
        draft.dirty = false;
        setSaveStatus('saved');
      }
      // 同步本地缓存并刷新左侧标题，避免整页重载导致输入框跳动
      const local = data && data.items.find((i) => i.id === id);
      if (local) {
        local.title = title;
        local.content = content;
        local.updatedAt = new Date().toISOString();
      }
      if (!binMode) {
        renderTree();
        if (selectedId === id) renderDetail();
      }
      return true;
    } catch (err) {
      setSaveStatus('error', err);
      return false;
    }
  })();

  draftSavePromise = task;
  try {
    return await task;
  } finally {
    if (draftSavePromise === task) draftSavePromise = null;
  }
}

// 切换条目 / 执行其它操作前先落盘；保存失败时询问用户是否放弃未保存内容
async function ensureDraftCommitted() {
  const ok = await commitDraft();
  if (ok) return true;
  return confirm('当前编辑内容保存失败，继续操作将丢失未保存的修改。仍要继续吗？');
}

// 选中条目（切换前先保存上一个条目的草稿）
async function selectItem(id) {
  if (id === selectedId) return;
  if (!(await ensureDraftCommitted())) return;
  if (selectedId !== id) setSaveStatus('');
  selectedId = id;
  renderTree();
  renderDetail();
}

// ---------- 异常提示条 ----------

function renderNotice() {
  const bar = $('noticeBar');
  if (!notice) {
    bar.hidden = true;
    return;
  }
  bar.hidden = false;
  bar.className = `notice-bar ${notice.type === 'corrupt' ? 'notice-danger' : 'notice-info'}`;
  $('noticeText').textContent = notice.message;
  $('btnNoticeRestore').hidden = !(notice.latestBackup || notice.type === 'corrupt');
}

// ---------- 筛选 ----------

function matchesFilters(item) {
  if (typeFilter && item.type !== typeFilter) return false;
  if (importanceFilter > 0 && item.importance < importanceFilter) return false;
  if (tagFilters.size > 0 && !item.tags.some((t) => tagFilters.has(t))) return false;
  const q = searchQuery.trim().toLowerCase();
  if (q && !item.title.toLowerCase().includes(q) && !item.content.toLowerCase().includes(q)) return false;
  return true;
}

// 自己匹配，或其后代有匹配 → 显示（保证推导路径可见）
function filterPass(item, memo) {
  if (memo.has(item.id)) return memo.get(item.id);
  memo.set(item.id, false); // 防环
  let show = matchesFilters(item);
  if (!show) {
    const kids = visibleItems().filter((c) => c.parentId === item.id);
    show = kids.some((k) => filterPass(k, memo));
  }
  memo.set(item.id, show);
  return show;
}

// ---------- 树形列表 ----------

// 父条目不可见（如已进回收站）时，子条目作为顶层显示
function isVisibleRoot(item) {
  return !item.parentId || !visibleItems().some((p) => p.id === item.parentId);
}

// ---------- 回收站列表 ----------

function renderBinList() {
  const tree = $('tree');
  tree.innerHTML = '';
  const items = trashedItems();
  if (items.length === 0) {
    $('treeEmpty').style.display = 'block';
    $('treeEmpty').innerHTML = '回收站是空的';
    return;
  }
  $('treeEmpty').style.display = 'none';
  items.forEach((item) => tree.appendChild(renderBinNode(item)));
}

function renderBinNode(item) {
  const row = document.createElement('div');
  row.className = 'tree-row' + (item.id === selectedId ? ' selected' : '');

  const icon = document.createElement('span');
  icon.className = 'node-icon';
  icon.textContent = '🗑';

  const title = document.createElement('span');
  title.className = 'node-title';
  title.textContent = item.title || '（无标题）';

  const badge = document.createElement('span');
  badge.className = `node-badge badge-${item.type}`;
  badge.textContent = TYPE_INFO[item.type].label;

  row.append(icon, title, badge);
  row.addEventListener('click', () => {
    selectedId = item.id;
    renderTree();
    renderDetail();
  });
  return row;
}

function renderTree() {
  if (binMode) { renderBinList(); return; }
  const tree = $('tree');
  tree.innerHTML = '';
  const anyFilter = anyFilterActive();
  const memo = new Map();
  const roots = visibleItems()
    .filter(isVisibleRoot)
    .filter((r) => !anyFilter || filterPass(r, memo))
    .sort(byCreated);

  if (roots.length === 0) {
    $('treeEmpty').style.display = 'block';
    $('treeEmpty').innerHTML = anyFilter
      ? '没有符合条件的条目'
      : '还没有条目<br>点左上角「＋ 新建」开始';
  } else {
    $('treeEmpty').style.display = 'none';
  }
  roots.forEach((root) => tree.appendChild(renderNode(root, 0, memo)));
}

function renderNode(item, depth, memo) {
  const anyFilter = anyFilterActive();
  const allChildren = visibleItems().filter((c) => c.parentId === item.id);
  const children = anyFilter ? allChildren.filter((c) => filterPass(c, memo)) : allChildren;
  const hasChildren = children.length > 0;
  // 筛选/搜索时强制展开，方便看到匹配的条目
  const isOpen = anyFilter ? true : expanded.has(item.id);

  const wrap = document.createElement('div');

  const row = document.createElement('div');
  row.className = 'tree-row' + (item.id === selectedId ? ' selected' : '');
  row.style.paddingLeft = `${8 + depth * 16}px`;

  const toggle = document.createElement('span');
  toggle.className = 'toggle' + (hasChildren ? '' : ' empty');
  toggle.textContent = hasChildren ? (isOpen ? '▾' : '▸') : '';
  toggle.addEventListener('click', (e) => {
    e.stopPropagation();
    if (anyFilter) return; // 筛选模式下强制展开
    if (expanded.has(item.id)) expanded.delete(item.id);
    else expanded.add(item.id);
    renderTree();
  });

  const icon = document.createElement('span');
  icon.className = 'node-icon';
  icon.textContent = TYPE_INFO[item.type].icon;

  const title = document.createElement('span');
  title.className = 'node-title';
  title.textContent = item.title || '（无标题）';

  const badge = document.createElement('span');
  badge.className = `node-badge badge-${item.type}`;
  badge.textContent = TYPE_INFO[item.type].label;

  const cb = document.createElement('input');
  cb.type = 'checkbox';
  cb.className = 'node-check';
  cb.checked = multiSelect.has(item.id);
  cb.title = '多选';
  cb.addEventListener('click', (e) => e.stopPropagation());
  cb.addEventListener('change', () => {
    if (cb.checked) multiSelect.add(item.id);
    else multiSelect.delete(item.id);
    renderBatchBar();
  });

  row.append(cb, toggle, icon, title);
  if (item.importance > 0) {
    const stars = document.createElement('span');
    stars.className = 'node-stars';
    stars.textContent = '★'.repeat(item.importance);
    row.appendChild(stars);
  }
  row.appendChild(badge);
  row.addEventListener('click', () => selectItem(item.id));
  wrap.appendChild(row);

  if (hasChildren && isOpen) {
    children.sort(byCreated).forEach((c) => wrap.appendChild(renderNode(c, depth + 1, memo)));
  }
  return wrap;
}

// ---------- 详情面板 ----------

function renderDetail() {
  if (binMode) { renderBinDetail(); return; }
  const item = data.items.find((i) => i.id === selectedId);
  $('binEditor').hidden = true;
  $('noSelection').hidden = !!item;
  $('editor').hidden = !item;
  if (!item) { resetDraft(null); return; }

  const info = TYPE_INFO[item.type];
  const badge = $('typeBadge');
  badge.textContent = `${info.icon} ${info.label}`;
  badge.className = `type-badge badge-${item.type}`;

  // 草稿同步：切换到新条目时重置草稿；没有未保存修改时用磁盘数据刷新输入框；
  // 有未保存修改时保留用户正在输入的内容，避免局部刷新冲掉编辑
  if (draft.id !== item.id) {
    draft = { id: item.id, title: item.title, content: item.content, dirty: false };
  }
  if (!draft.dirty) {
    if ($('titleInput').value !== item.title) $('titleInput').value = item.title;
    if ($('contentInput').value !== item.content) $('contentInput').value = item.content;
    draft.title = item.title;
    draft.content = item.content;
  }
  $('metaInfo').textContent =
    `创建于 ${new Date(item.createdAt).toLocaleString('zh-CN')}` +
    (item.updatedAt !== item.createdAt ? ` · 更新于 ${new Date(item.updatedAt).toLocaleString('zh-CN')}` : '');

  renderStars(item);
  renderTags(item);

  // 派生菜单：只列出可以向下派生的层级
  const menu = $('deriveMenu');
  menu.innerHTML = '';
  const targets = DERIVE_TARGETS[item.type] || [];
  $('btnDerive').style.display = targets.length > 0 ? '' : 'none';
  targets.forEach((t) => {
    const b = document.createElement('button');
    b.className = 'dropdown-item';
    b.textContent = `${TYPE_INFO[t].icon} 派生为${TYPE_INFO[t].label}`;
    b.addEventListener('click', () => derive(t));
    menu.appendChild(b);
  });
}

// 回收站详情：只读展示 + 恢复 / 彻底删除
function renderBinDetail() {
  const item = data.items.find((i) => i.id === selectedId);
  $('noSelection').hidden = !!item;
  $('editor').hidden = true;
  $('binEditor').hidden = !item;
  if (!item) return;

  const info = TYPE_INFO[item.type];
  const badge = $('binTypeBadge');
  badge.textContent = `${info.icon} ${info.label}`;
  badge.className = `type-badge badge-${item.type}`;

  $('binTitle').textContent = item.title || '（无标题）';
  $('binContent').textContent = item.content || '（无内容）';
  $('binMeta').textContent = `删除于 ${new Date(item.trashedAt).toLocaleString('zh-CN')}`;
}

// 五档星级：点击设星，再点同一颗星取消
function renderStars(item) {
  const stars = $('stars');
  stars.innerHTML = '';
  for (let n = 1; n <= 5; n++) {
    const s = document.createElement('span');
    s.className = 'star' + (n <= item.importance ? ' filled' : '');
    s.textContent = '★';
    s.addEventListener('click', async () => {
      if (!(await ensureDraftCommitted())) return;
      const newVal = item.importance === n ? 0 : n;
      try {
        await window.api.saveItem({ id: item.id, importance: newVal });
      } catch (err) {
        handleError(err);
        return;
      }
      await refresh();
    });
    stars.appendChild(s);
  }
}

// 标签：芯片展示 + × 删除
function renderTags(item) {
  const chips = $('tagChips');
  chips.innerHTML = '';
  item.tags.forEach((t) => {
    const chip = document.createElement('span');
    chip.className = 'tag-chip';
    const label = document.createElement('span');
    label.textContent = t;
    const x = document.createElement('span');
    x.className = 'tag-x';
    x.textContent = '×';
    x.title = '移除标签';
    x.addEventListener('click', async () => {
      if (!(await ensureDraftCommitted())) return;
      try {
        await window.api.saveItem({ id: item.id, tags: item.tags.filter((v) => v !== t) });
      } catch (err) {
        handleError(err);
        return;
      }
      await refresh();
    });
    chip.append(label, x);
    chips.appendChild(chip);
  });
}

// 在选中条目下派生一个新条目（新条目自动选中）
async function derive(type) {
  const parent = data.items.find((i) => i.id === selectedId);
  if (!parent) return;
  if (!(await ensureDraftCommitted())) { closeDropdowns(); return; }
  let child;
  try {
    child = await window.api.saveItem({
      type,
      title: '',
      content: '',
      parentId: parent.id
    });
  } catch (err) {
    closeDropdowns();
    handleError(err);
    return;
  }
  expanded.add(parent.id); // 自动展开父节点，让新条目可见
  selectedId = child.id;
  setSaveStatus('');
  closeDropdowns();
  await refresh();
}

// ---------- 下拉菜单 ----------

function toggleDropdown(menuId) {
  const menu = $(menuId);
  const parent = menu.parentElement;
  const wasOpen = parent.classList.contains('open');
  closeDropdowns();
  if (!wasOpen) parent.classList.add('open');
}

function closeDropdowns() {
  document.querySelectorAll('.dropdown.open').forEach((d) => d.classList.remove('open'));
}

document.addEventListener('click', (e) => {
  if (!e.target.closest('.dropdown')) closeDropdowns();
});

// ---------- 筛选控件 ----------

function updateFilterLabels() {
  $('btnTypeFilter').textContent = typeFilter
    ? `${TYPE_INFO[typeFilter].icon} ${TYPE_INFO[typeFilter].label}`
    : '类型 ▾';
  $('btnImportanceFilter').textContent = importanceFilter > 0 ? `★ ${importanceFilter} 星以上` : '星级 ▾';
  $('btnTagFilter').textContent = tagFilters.size > 0 ? `标签(${tagFilters.size}) ▾` : '标签 ▾';

  $('btnTypeFilter').classList.toggle('filter-active', typeFilter !== null);
  $('btnImportanceFilter').classList.toggle('filter-active', importanceFilter > 0);
  $('btnTagFilter').classList.toggle('filter-active', tagFilters.size > 0);
}

// ---------- 回收站 ----------

function updateBinLabel() {
  const n = data.items.filter((i) => i.trashedAt).length;
  $('btnBin').textContent = n > 0 ? `🗑 回收站(${n})` : '🗑 回收站';
}

// 回收站模式下搜索与筛选不生效，禁用避免困惑
function updateBinUI() {
  $('btnBin').classList.toggle('filter-active', binMode);
  $('btnHome').classList.toggle('filter-active', !binMode);
  $('searchInput').disabled = binMode;
  $('btnTypeFilter').disabled = binMode;
  $('btnImportanceFilter').disabled = binMode;
  $('btnTagFilter').disabled = binMode;
}

// 标签筛选菜单：列出全部已有标签，点击勾选/取消（菜单保持打开可多选）
function renderTagMenu() {
  const menu = $('tagMenu');
  menu.innerHTML = '';
  const tags = new Set();
  visibleItems().forEach((i) => i.tags.forEach((t) => tags.add(t)));
  if (tags.size === 0) {
    const empty = document.createElement('div');
    empty.className = 'menu-empty';
    empty.textContent = '暂无标签';
    menu.appendChild(empty);
    return;
  }
  [...tags].sort().forEach((t) => {
    const b = document.createElement('button');
    b.className = 'dropdown-item';
    b.textContent = `${tagFilters.has(t) ? '✓ ' : ''}${t}`;
    b.addEventListener('click', () => {
      if (tagFilters.has(t)) tagFilters.delete(t);
      else tagFilters.add(t);
      renderTagMenu();
      updateFilterLabels();
      renderTree();
    });
    menu.appendChild(b);
  });
}

// ---------- 多选批量编辑 ----------

function selectedItems() {
  return visibleItems().filter((i) => multiSelect.has(i.id));
}

function renderBatchBar() {
  const items = selectedItems();
  const bar = $('batchBar');
  if (binMode || items.length === 0) { bar.style.display = 'none'; return; }
  bar.style.display = 'block';
  $('batchInfo').textContent = `已选 ${items.length} 项`;
  renderBatchStars(items);
  renderBatchTags(items);
}

// 批量星级：所有选中项星级一致时显示该星级（点同一颗星取消）；不一致时点几星统一设为几星
function renderBatchStars(items) {
  const stars = $('batchStars');
  stars.innerHTML = '';
  const common = items.every((i) => i.importance === items[0].importance) ? items[0].importance : 0;
  for (let n = 1; n <= 5; n++) {
    const s = document.createElement('span');
    s.className = 'star' + (n <= common ? ' filled' : '');
    s.textContent = '★';
    s.addEventListener('click', async () => {
      if (!(await ensureDraftCommitted())) return;
      const newVal = common === n ? 0 : n;
      try {
        await window.api.updateMany(items.map((i) => i.id), { importance: newVal });
      } catch (err) {
        handleError(err);
        return;
      }
      await refresh();
    });
    stars.appendChild(s);
  }
}

// 批量标签：芯片显示所有选中项共有的标签，× 从全部选中项移除；输入框统一添加
function renderBatchTags(items) {
  const chips = $('batchTagChips');
  chips.innerHTML = '';
  const common = items[0].tags.filter((t) => items.every((i) => i.tags.includes(t)));
  common.forEach((t) => {
    const chip = document.createElement('span');
    chip.className = 'tag-chip';
    const label = document.createElement('span');
    label.textContent = t;
    const x = document.createElement('span');
    x.className = 'tag-x';
    x.textContent = '×';
    x.title = `从全部选中项移除「${t}」`;
    x.addEventListener('click', async () => {
      if (!(await ensureDraftCommitted())) return;
      try {
        await window.api.updateMany(items.map((i) => i.id), { removeTag: t });
      } catch (err) {
        handleError(err);
        return;
      }
      await refresh();
    });
    chip.append(label, x);
    chips.appendChild(chip);
  });
}

$('btnBatchAddTag').addEventListener('click', async () => {
  const val = $('batchTagInput').value.trim();
  const items = selectedItems();
  if (!val || items.length === 0) return;
  if (!(await ensureDraftCommitted())) return;
  try {
    await window.api.updateMany(items.map((i) => i.id), { addTag: val });
  } catch (err) {
    handleError(err);
    return;
  }
  $('batchTagInput').value = '';
  await refresh();
});

$('batchTagInput').addEventListener('keydown', (e) => {
  if (e.key === 'Enter' && !e.isComposing) $('btnBatchAddTag').click();
});

$('btnClearMulti').addEventListener('click', () => {
  multiSelect.clear();
  renderTree();
  renderBatchBar();
});

// ---------- 事件 ----------

$('btnNew').addEventListener('click', () => toggleDropdown('newMenu'));

$('btnBin').addEventListener('click', async () => {
  if (binMode) return;
  if (!(await ensureDraftCommitted())) return;
  binMode = true;
  multiSelect.clear();
  selectedId = null;
  updateBinUI();
  renderBatchBar();
  renderTree();
  renderDetail();
});

$('btnHome').addEventListener('click', () => {
  if (!binMode) return;
  binMode = false;
  selectedId = null;
  setSaveStatus('');
  updateBinUI();
  renderTree();
  renderDetail();
});

$('btnOpenDataFolder').addEventListener('click', () => window.api.openDataFolder());

$('btnRestore').addEventListener('click', async () => {
  const item = data.items.find((i) => i.id === selectedId);
  if (!item) return;
  await window.api.restoreItem(item.id);
  // 恢复后切回主视图并选中该条目，让用户立刻看到它回来了
  binMode = false;
  selectedId = item.id;
  updateBinUI();
  // 若父级是折叠状态，逐级展开保证恢复的条目可见
  let p = item.parentId;
  while (p) {
    expanded.add(p);
    const parent = data.items.find((i) => i.id === p);
    p = parent ? parent.parentId : null;
  }
  await refresh();
});

$('btnPurge').addEventListener('click', async () => {
  const item = data.items.find((i) => i.id === selectedId);
  if (!item) return;
  if (!confirm(`确定要彻底删除「${item.title || '（无标题）'}」吗？\n彻底删除后无法恢复！`)) return;
  if (!confirm('再次确认：真的要永久删除这条内容吗？此操作不可撤销。')) return;
  try {
    await window.api.purgeItem(item.id);
  } catch (err) {
    handleError(err);
    return;
  }
  selectedId = null;
  await refresh();
});

$('btnDerive').addEventListener('click', () => toggleDropdown('deriveMenu'));

$('btnTypeFilter').addEventListener('click', () => toggleDropdown('typeMenu'));

$('btnImportanceFilter').addEventListener('click', () => toggleDropdown('importanceMenu'));

$('btnTagFilter').addEventListener('click', () => {
  renderTagMenu();
  toggleDropdown('tagMenu');
});

document.querySelectorAll('#newMenu [data-type]').forEach((b) => {
  b.addEventListener('click', async () => {
    if (!(await ensureDraftCommitted())) { closeDropdowns(); return; }
    let item;
    try {
      item = await window.api.saveItem({ type: b.dataset.type, title: '', content: '' });
    } catch (err) {
      closeDropdowns();
      handleError(err);
      return;
    }
    binMode = false; // 新建后回到主视图，让新条目可见
    updateBinUI();
    selectedId = item.id;
    setSaveStatus('');
    closeDropdowns();
    await refresh();
  });
});

document.querySelectorAll('#typeMenu [data-type]').forEach((b) => {
  b.addEventListener('click', () => {
    typeFilter = b.dataset.type || null;
    closeDropdowns();
    updateFilterLabels();
    renderTree();
  });
});

document.querySelectorAll('#importanceMenu [data-min]').forEach((b) => {
  b.addEventListener('click', () => {
    importanceFilter = parseInt(b.dataset.min, 10) || 0;
    closeDropdowns();
    updateFilterLabels();
    renderTree();
  });
});

$('searchInput').addEventListener('input', () => {
  searchQuery = $('searchInput').value;
  renderTree();
});

// 手动保存按钮（自动保存之外的手动兜底，同时刷新时间信息）
$('btnSave').addEventListener('click', async () => {
  if (!selectedId) return;
  if (!(await ensureDraftCommitted())) return;
  await refresh();
});

$('btnTrash').addEventListener('click', async () => {
  const item = data.items.find((i) => i.id === selectedId);
  if (!item) return;
  if (!confirm(`确定要删除「${item.title || '（无标题）'}」吗？\n删除后可在顶栏「回收站」中找回。`)) return;
  try {
    await window.api.trashItem(item.id);
  } catch (err) {
    handleError(err);
    return;
  }
  discardDraft();
  setSaveStatus('');
  selectedId = null;
  await refresh();
});

// 标签：回车或点「添加」按钮提交（回车忽略输入法候选确认）
async function addTagFromInput() {
  const item = data.items.find((i) => i.id === selectedId);
  const val = $('tagInput').value.trim();
  if (!item || !val) return;
  if (!(await ensureDraftCommitted())) return;
  if (!item.tags.includes(val)) {
    try {
      await window.api.saveItem({ id: item.id, tags: [...item.tags, val] });
    } catch (err) {
      handleError(err);
      return;
    }
  }
  $('tagInput').value = '';
  await refresh();
}

$('tagInput').addEventListener('keydown', (e) => {
  if (e.key === 'Enter' && !e.isComposing) addTagFromInput();
});

$('btnAddTag').addEventListener('click', () => addTagFromInput());

// 标题 / 正文：输入即标记草稿，防抖自动保存
$('titleInput').addEventListener('input', markDirty);
$('contentInput').addEventListener('input', markDirty);
$('titleInput').addEventListener('blur', () => { commitDraft(); });
$('contentInput').addEventListener('blur', () => { commitDraft(); });
$('saveStatus').addEventListener('click', () => {
  if ($('saveStatus').classList.contains('status-error')) commitDraft();
});

// ---------- 备份恢复与导出 ----------

$('btnMore').addEventListener('click', () => toggleDropdown('moreMenu'));

$('btnBackups').addEventListener('click', () => {
  closeDropdowns();
  openBackupModal();
});

$('btnExport').addEventListener('click', async () => {
  closeDropdowns();
  if (!(await ensureDraftCommitted())) return;
  try {
    const res = await window.api.exportData();
    if (res && res.ok) alert(`数据已导出到：\n${res.path}`);
  } catch (err) {
    handleError(err);
  }
});

$('btnCloseBackup').addEventListener('click', () => closeBackupModal());
$('backupModal').addEventListener('click', (e) => {
  if (e.target === $('backupModal')) closeBackupModal();
});

$('btnNoticeDismiss').addEventListener('click', () => {
  notice = null;
  renderNotice();
});

$('btnNoticeRestore').addEventListener('click', () => openBackupModal());

function formatBackupName(name) {
  const m = name.match(/^data-(\d{4})(\d{2})(\d{2})-(\d{2})(\d{2})(\d{2})\.json$/);
  if (!m) return name;
  return `${m[1]}-${m[2]}-${m[3]} ${m[4]}:${m[5]}:${m[6]}`;
}

function closeBackupModal() {
  $('backupModal').hidden = true;
  backupModalOpen = false;
}

async function openBackupModal() {
  if (!(await ensureDraftCommitted())) return;
  await renderBackupList();
  $('backupModal').hidden = false;
  backupModalOpen = true;
}

async function renderBackupList() {
  const list = $('backupList');
  list.innerHTML = '';
  let backups = [];
  try {
    backups = await window.api.listBackups();
  } catch (err) {
    handleError(err);
    return;
  }
  if (backups.length === 0) {
    const empty = document.createElement('div');
    empty.className = 'backup-empty';
    empty.textContent = '暂无自动备份（每天首次写入或启动时会自动生成一份）。';
    list.appendChild(empty);
    return;
  }
  backups.forEach((b) => {
    const row = document.createElement('div');
    row.className = 'backup-row';

    const name = document.createElement('span');
    name.className = 'backup-name';
    name.textContent = formatBackupName(b.name);

    const meta = document.createElement('span');
    meta.className = 'backup-meta';
    meta.textContent = `${Math.max(1, Math.round(b.size / 1024))} KB`;

    const btn = document.createElement('button');
    btn.className = 'primary';
    btn.textContent = '恢复此备份';
    btn.addEventListener('click', async () => {
      if (!confirm(`确定用 ${name.textContent} 的备份覆盖当前数据吗？\n当前数据会另存一份 before-restore 快照，选错还能找回。`)) return;
      try {
        await window.api.restoreBackup(b.name);
      } catch (err) {
        handleError(err);
        return;
      }
      discardDraft();
      selectedId = null;
      binMode = false;
      setSaveStatus('');
      updateBinUI();
      closeBackupModal();
      await refresh();
      alert('已从备份恢复。');
    });

    row.append(name, meta, btn);
    list.appendChild(row);
  });
}

// ---------- 关闭窗口前落盘 ----------

window.api.onRequestClose(async () => {
  const ok = await commitDraft();
  if (!ok) {
    const leave = confirm('当前修改保存失败，关闭窗口将丢失未保存的内容。仍要关闭吗？');
    if (!leave) return;
  }
  window.api.confirmClose();
});

// ---------- 键盘快捷键 ----------

document.addEventListener('keydown', (e) => {
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 's') {
    e.preventDefault();
    commitDraft();
    return;
  }
  if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'f') {
    e.preventDefault();
    if (!binMode) {
      $('searchInput').focus();
      $('searchInput').select();
    }
    return;
  }
  if (e.key === 'Escape') {
    if (backupModalOpen) closeBackupModal();
    else closeDropdowns();
  }
});

// ---------- 启动 ----------

refresh();
