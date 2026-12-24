const seed = [
  { id: 'finder', name: 'Finder', glyph: '⌘', tint: 'linear-gradient(145deg,#386e91,#15334a)', kind: '系统工具', folderId: null },
  { id: 'browser', name: '浏览器', glyph: '◉', tint: 'linear-gradient(145deg,#b17640,#61341d)', kind: '网络', folderId: null },
  { id: 'notes', name: '备忘录', glyph: '▤', tint: 'linear-gradient(145deg,#c3a255,#55451c)', kind: '效率', folderId: 'daily' },
  { id: 'music', name: '音乐', glyph: '♫', tint: 'linear-gradient(145deg,#ac526a,#512435)', kind: '娱乐', folderId: 'daily' },
];
const defaultFolders = [{ id: 'daily', name: '日常', createdAt: 1 }];
let apps = readStorage('lyra-apps', seed);
let folders = readStorage('lyra-folders', defaultFolders);
let effect = readStorage('lyra-effect', 'acrylic');
let draggedId = null;
let modalMode = 'app';
const el = selector => document.querySelector(selector);
const icons = { Finder: '⌘', '浏览器': '◉', '备忘录': '▤', '音乐': '♫', Calendar: '▦', Photos: '◉', Terminal: '›', Settings: '⚙', Mail: '✉', '地图': '⌖', '日历': '▦', '照片': '◉', '邮件': '✉' };
const tints = ['linear-gradient(145deg,#648f72,#203a29)', 'linear-gradient(145deg,#947942,#4a391e)', 'linear-gradient(145deg,#6b78a5,#313a5b)', 'linear-gradient(145deg,#92617c,#4b2c43)', 'linear-gradient(145deg,#638a9b,#253d49)'];

function readStorage(key, fallback) {
  try {
    const value = localStorage.getItem(key);
    return value ? JSON.parse(value) : fallback;
  } catch {
    return fallback;
  }
}

function save() {
  localStorage.setItem('lyra-apps', JSON.stringify(apps));
  localStorage.setItem('lyra-folders', JSON.stringify(folders));
  localStorage.setItem('lyra-effect', effect);
}

function safeText(value) {
  return String(value).replace(/[&<>"']/g, char => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[char]);
}

function updateCount() {
  el('#appCount').textContent = String(apps.length).padStart(2, '0');
  el('#statApps').textContent = apps.length;
  el('#itemCountLabel').textContent = `${apps.length} ITEMS`;
}

function renderDock() {
  const dock = el('#dockItems');
  dock.innerHTML = '';
  apps.forEach(item => {
    if (item.folderId) return;
    const button = document.createElement('button');
    button.className = 'dock-icon';
    button.title = item.name;
    button.setAttribute('aria-label', `打开 ${item.name}`);
    button.style.background = item.tint || tints[0];
    button.textContent = item.glyph || icons[item.name] || item.name.slice(0, 1).toUpperCase();
    button.addEventListener('click', () => {
      button.animate([{ transform: 'translateY(0) scale(1)' }, { transform: 'translateY(-7px) scale(1.12)' }, { transform: 'translateY(0) scale(1)' }], { duration: 280, easing: 'cubic-bezier(.2,.8,.2,1)' });
    });
    dock.append(button);
  });
  folders.forEach(folder => {
    const contents = apps.filter(item => item.folderId === folder.id);
    if (!contents.length) return;
    const button = document.createElement('button');
    button.className = 'dock-icon folder-dock-icon';
    button.title = folder.name;
    button.setAttribute('aria-label', `文件夹 ${folder.name}`);
    button.style.background = 'linear-gradient(145deg,#52765b,#243a29)';
    button.textContent = contents.slice(0, 3).map(item => item.glyph || '•').join('');
    button.addEventListener('click', () => openFolderModal(folder.id));
    dock.append(button);
  });
  updateCount();
}

function renderApps() {
  const list = el('#appList');
  list.innerHTML = '';
  if (!apps.length) list.innerHTML = '<div class="empty-state">还没有添加应用，点击右上角添加一个。</div>';
  apps.forEach(item => {
    const folder = folders.find(entry => entry.id === item.folderId);
    const row = document.createElement('div');
    row.className = 'app-row';
    row.draggable = true;
    row.dataset.id = item.id;
    row.innerHTML = `<span class="app-icon" style="background:${safeText(item.tint || tints[0])}">${safeText(item.glyph || '◈')}</span><span class="app-info"><strong>${safeText(item.name)}</strong><small>${folder ? `归入「${safeText(folder.name)}」` : safeText(item.path || item.kind || 'Dock 应用')}</small></span><span class="app-kind">${safeText(item.kind || 'APP')}</span><button class="row-menu" aria-label="移除 ${safeText(item.name)}">×</button>`;
    row.addEventListener('dragstart', () => { draggedId = item.id; row.classList.add('dragging'); });
    row.addEventListener('dragend', () => { draggedId = null; row.classList.remove('dragging'); document.querySelectorAll('.folder-tile').forEach(tile => tile.classList.remove('drop-target')); });
    row.querySelector('.row-menu').addEventListener('click', () => { apps = apps.filter(entry => entry.id !== item.id); save(); renderAll(); });
    list.append(row);
  });
  const folderList = el('#folderList');
  folderList.innerHTML = '';
  if (!folders.length) folderList.innerHTML = '<div class="empty-state">创建文件夹来整合你的应用。</div>';
  folders.forEach(folder => {
    const members = apps.filter(item => item.folderId === folder.id);
    const tile = document.createElement('div');
    tile.className = 'folder-tile';
    tile.dataset.folder = folder.id;
    tile.innerHTML = `<div class="folder-art"><span></span><span></span><span></span><span></span></div><span class="folder-meta"><strong>${safeText(folder.name)}</strong><small>${members.length} 个应用${members.length ? ` · ${members.slice(0, 2).map(item => safeText(item.name)).join('、')}` : ''}</small></span><span class="folder-actions"><button class="folder-open" aria-label="打开 ${safeText(folder.name)}">↗</button><button class="folder-delete" aria-label="删除文件夹 ${safeText(folder.name)}">×</button></span>`;
    tile.addEventListener('dragover', event => { event.preventDefault(); tile.classList.add('drop-target'); });
    tile.addEventListener('dragleave', () => tile.classList.remove('drop-target'));
    tile.addEventListener('drop', event => {
      event.preventDefault();
      if (!draggedId) return;
      const item = apps.find(entry => entry.id === draggedId);
      if (item) item.folderId = folder.id;
      save();
      renderAll();
    });
    tile.querySelector('.folder-delete').addEventListener('click', () => {
      apps.forEach(item => { if (item.folderId === folder.id) item.folderId = null; });
      folders = folders.filter(entry => entry.id !== folder.id);
      save();
      renderAll();
    });
    tile.querySelector('.folder-open').addEventListener('click', () => openFolderModal(folder.id));
    folderList.append(tile);
  });
  updateCount();
}

function renderAll() { renderDock(); renderApps(); }

function applyEffect(nextEffect, label) {
  effect = nextEffect;
  const dock = el('#dockPreview');
  dock.className = `dock-shell dock-${effect}`;
  dock.dataset.effect = effect;
  el('#previewEffectLabel').textContent = label;
  el('#selectedEffectName').textContent = label;
  el('#statEffect').textContent = label;
  document.querySelectorAll('.theme-card').forEach(card => card.classList.toggle('selected', card.dataset.effect === effect));
  save();
}

function openView(view) {
  const labels = { overview: '概览', dock: 'Dock 主题', apps: '应用与文件夹', performance: '性能' };
  document.querySelectorAll('.side-link').forEach(button => button.classList.toggle('active', button.dataset.view === view));
  document.querySelectorAll('.view').forEach(panel => panel.classList.toggle('active-view', panel.dataset.panel === view));
  el('#viewTitle').textContent = labels[view] || '概览';
}

function openModal(mode) {
  modalMode = mode;
  const isFolder = mode === 'folder';
  el('#modalInput').parentElement.style.display = '';
  el('#modalEyebrow').textContent = isFolder ? 'NEW FOLDER' : 'ADD APP';
  el('#modalTitle').textContent = isFolder ? '创建一个文件夹' : '添加一个应用';
  el('#modalDescription').textContent = isFolder ? '给一组常用工具起个容易找到的名字。' : '给 Dock 放入一个你每天都会打开的工具。';
  el('#modalInput').placeholder = isFolder ? '例如：创作工具' : '例如：Notion';
  el('#modalConfirm').textContent = isFolder ? '创建文件夹' : '确认添加';
  el('#modalInput').value = '';
  el('#modalBackdrop').classList.remove('hidden');
  el('#modalInput').focus();
}

function closeModal() { el('#modalBackdrop').classList.add('hidden'); }

function confirmModal() {
  const name = el('#modalInput').value.trim();
  if (!name) { el('#modalInput').focus(); return; }
  if (modalMode === 'folder') folders.push({ id: `folder-${Date.now()}`, name, createdAt: Date.now() });
  else apps.push({ id: `app-${Date.now()}`, name, glyph: icons[name] || name.slice(0, 1).toUpperCase(), tint: tints[apps.length % tints.length], kind: '自定义', folderId: null });
  save();
  renderAll();
  closeModal();
}

function openFolderModal(folderId) {
  const folder = folders.find(entry => entry.id === folderId);
  if (!folder) return;
  const members = apps.filter(item => item.folderId === folderId);
  if (!members.length) { openView('apps'); return; }
  modalMode = 'folderContents';
  el('#modalEyebrow').textContent = 'FOLDER';
  el('#modalTitle').textContent = folder.name;
  el('#modalDescription').textContent = members.map(item => item.name).join('  ·  ');
  el('#modalInput').parentElement.style.display = 'none';
  el('#modalConfirm').textContent = '完成';
  el('#modalBackdrop').classList.remove('hidden');
}

function openAppPicker() {
  if (window.lyra?.pickApp) {
    window.lyra.pickApp().then(app => {
      if (!app) return;
      apps.push({ id: `app-${Date.now()}`, name: app.name, glyph: app.glyph || app.name.slice(0, 1).toUpperCase(), tint: tints[apps.length % tints.length], kind: '桌面应用', path: app.path, folderId: null });
      save();
      renderAll();
    });
    return;
  }
  openModal('app');
}

el('#startButton').addEventListener('click', () => { el('#landing').classList.add('hidden'); el('#workspace').classList.remove('hidden'); });
el('#homeButton').addEventListener('click', event => { event.preventDefault(); el('#workspace').classList.add('hidden'); el('#landing').classList.remove('hidden'); });
document.querySelectorAll('.side-link').forEach(button => button.addEventListener('click', () => openView(button.dataset.view)));
document.querySelectorAll('[data-jump]').forEach(button => button.addEventListener('click', () => openView(button.dataset.jump)));
document.querySelectorAll('.theme-card').forEach(card => card.addEventListener('click', () => applyEffect(card.dataset.effect, card.dataset.label)));
el('#newAppButton').addEventListener('click', openAppPicker);
el('#dockAdd').addEventListener('click', openAppPicker);
el('#newFolderButton').addEventListener('click', () => openModal('folder'));
el('#modalClose').addEventListener('click', closeModal);
el('#modalCancel').addEventListener('click', closeModal);
el('#modalBackdrop').addEventListener('click', event => { if (event.target === el('#modalBackdrop')) closeModal(); });
el('#modalConfirm').addEventListener('click', () => { if (modalMode === 'folderContents') { closeModal(); return; } confirmModal(); });
el('#modalInput').addEventListener('keydown', event => { if (event.key === 'Enter') confirmModal(); if (event.key === 'Escape') closeModal(); });
el('#iconSizeRange').addEventListener('input', event => { document.documentElement.style.setProperty('--icon-size', `${event.target.value}px`); el('#iconSizeValue').textContent = `${event.target.value}px`; });
el('#magnifyRange').addEventListener('input', event => { document.documentElement.style.setProperty('--magnify', event.target.value); el('#magnifyValue').textContent = `${Number(event.target.value).toFixed(2)}×`; });
el('#tintToggle').addEventListener('click', event => { const button = event.currentTarget; const active = button.classList.toggle('active'); button.setAttribute('aria-checked', String(active)); });
el('#settingsButton').addEventListener('click', () => openView('performance'));

applyEffect(effect, ({ acrylic: '亚克力', liquid: '液态玻璃', none: '无背景', graphite: '石墨黑' })[effect] || '亚克力');
renderAll();
