/* ── DockIcon Web Component ──────────────────────────────────────────────── */
class DockIcon extends HTMLElement {
  static observedAttributes = ['name'];
  connectedCallback()              { this._update(); }
  attributeChangedCallback()       { this._update(); }
  _update() {
    const name = this.getAttribute('name') || '';
    const url  = `/images/${encodeURIComponent(name)}.svg`;
    this.style.maskImage         = `url('${url}')`;
    this.style.webkitMaskImage   = `url('${url}')`;
  }
}
customElements.define('dock-icon', DockIcon);

/* ── i18n ─────────────────────────────────────────────────────────────────── */
// Active locale strings (loaded from /locales/{code}.json)
let Locale = {};   // { meta: { name, dir }, key: "value", … }

async function loadLocale(code) {
  try {
    const r = await fetch(`/locales/${encodeURIComponent(code)}.json`);
    if (!r.ok) throw new Error(`HTTP ${r.status}`);
    Locale = await r.json();
    return true;
  } catch (e) {
    console.warn(`[i18n] Could not load locale "${code}":`, e);
    return false;
  }
}

function t(key) {
  return Locale[key] ?? key;
}

function applyLocale() {
  const dir      = Locale.meta?.dir   ?? 'ltr';
  const fontList = Locale.meta?.fonts ?? ['Inter', 'Segoe UI', 'Arial', 'sans-serif'];
  // Quote each token that contains a space; leave generic families unquoted
  const generics = new Set(['serif','sans-serif','monospace','cursive','fantasy','system-ui']);
  const fonts = fontList
    .map(f => generics.has(f) ? f : (f.includes(' ') ? `'${f}'` : f))
    .join(', ');
  const html = document.documentElement;
  html.setAttribute('lang', State.lang);
  html.setAttribute('dir',  dir);
  html.style.setProperty('--font-stack', fonts);
  translateAll();
}

function translateAll() {
  document.querySelectorAll('[data-i18n]').forEach(el => {
    el.textContent = t(el.dataset.i18n);
  });
  document.querySelectorAll('[data-i18n-placeholder]').forEach(el => {
    el.placeholder = t(el.dataset.i18nPlaceholder);
  });
  document.querySelectorAll('[data-i18n-title]').forEach(el => {
    el.title = t(el.dataset.i18nTitle);
  });
}

/* ── App state ────────────────────────────────────────────────────────────── */
const State = {
  lang:    'en',
  session: { isAuthenticated: false, securityMode: 'NoAuth' },
  items:   [],
  activeTab: 'file',
};

/* ── Main app object ──────────────────────────────────────────────────────── */
const App = (() => {
  const _selection = new Set();

  // ── Initialise ─────────────────────────────────────────────────────────────
  async function init() {
    _initTheme();
    const saved = localStorage.getItem('dd_lang') ?? 'en';
    await _switchLang(saved);
    await _loadLangOptions();
    await refreshSession();
    render();
    document.addEventListener('paste', _onGlobalPaste);
  }

  // ── Theme ────────────────────────────────────────────────────────────────────
  function _initTheme() {
    const saved = localStorage.getItem('dd_theme');
    if (saved) {
      _applyTheme(saved);
    } else {
      // Follow system preference; fall back to light
      const prefersDark = window.matchMedia('(prefers-color-scheme: dark)').matches;
      _applyTheme(prefersDark ? 'dark' : 'light');
      // React to future system changes (only when user hasn't overridden)
      window.matchMedia('(prefers-color-scheme: dark)')
        .addEventListener('change', e => {
          if (!localStorage.getItem('dd_theme')) _applyTheme(e.matches ? 'dark' : 'light');
        });
    }
  }

  function _applyTheme(theme) {
    document.documentElement.setAttribute('data-theme', theme);
    const btn = document.getElementById('theme-toggle');
    if (btn) btn.setAttribute('name', theme === 'dark' ? 'sun' : 'moon');
  }

  function toggleTheme() {
    const current = document.documentElement.getAttribute('data-theme');
    const next = current === 'dark' ? 'light' : 'dark';
    _applyTheme(next);
    localStorage.setItem('dd_theme', next);
  }

  // ── Language ────────────────────────────────────────────────────────────────
  async function _switchLang(code) {
    const ok = await loadLocale(code);
    if (!ok && code !== 'en') {
      console.warn('[i18n] Falling back to en');
      await loadLocale('en');
      code = 'en';
    }
    State.lang = code;
    localStorage.setItem('dd_lang', code);
    applyLocale();
  }

  async function onLangChange(selectEl) {
    await _switchLang(selectEl.value);
    render();
  }

  async function _loadLangOptions() {
    const sel = document.getElementById('lang-select');
    if (!sel) return;
    try {
      const r = await fetch('/locales/index.json');
      if (!r.ok) return;
      const langs = await r.json();   // [{ code, name }, …]
      sel.innerHTML = langs.map(l =>
        `<option value="${escHtml(l.code)}"${l.code === State.lang ? ' selected' : ''}>${escHtml(l.name)}</option>`
      ).join('');
    } catch (e) {
      console.error('[i18n] Could not load locale index:', e);
    }
  }

  // ── Session ─────────────────────────────────────────────────────────────────
  async function refreshSession() {
    try {
      const r = await fetch('/api/session');
      if (r.ok) State.session = await r.json();
    } catch (e) { console.error('session error', e); }
  }

  // ── Render ──────────────────────────────────────────────────────────────────
  function render() {
    const mode = (State.session.securityMode || 'NoAuth').toLowerCase();
    const auth = State.session.isAuthenticated;

    document.getElementById('logout-btn').classList.toggle('hidden', !auth);

    const canAccess = auth || mode === 'noauth';
    showPanel('login-panel',  mode !== 'noauth' && !auth);
    showPanel('upload-panel', canAccess);
    showPanel('items-panel',  canAccess || mode === 'mixed');

    translateAll();
    renderItems();
  }

  function showPanel(id, visible) {
    const el = document.getElementById(id);
    if (el) el.classList.toggle('hidden', !visible);
  }

  // ── Login ────────────────────────────────────────────────────────────────────
  async function login() {
    const code = document.getElementById('totp-input').value.trim();
    const err  = document.getElementById('login-error');
    err.classList.add('hidden');

    try {
      const r    = await api('POST', '/api/auth/totp', { code });
      const data = await r.json();
      if (r.status === 429) { showErr(err, t('rateLimited')); return; }
      if (!r.ok || !data.success) { showErr(err, t('loginFail')); return; }
      document.getElementById('totp-input').value = '';
      await refreshSession();
      render();
      await loadItems();
      toast(t('loginOk'), 'success');
    } catch (e) { showErr(err, t('serverError')); }
  }

async function logout() {
    toggleSelectAll(false);
    await api('POST', '/api/auth/logout');
    await refreshSession();
    render();
    await loadItems();
  }

  function showErr(el, msg) {
    el.textContent = msg;
    el.classList.remove('hidden');
  }

  // ── Tab ──────────────────────────────────────────────────────────────────────
  function switchTab(tab) {
    State.activeTab = tab;
    document.getElementById('file-section').classList.toggle('hidden', tab !== 'file');
    document.getElementById('text-section').classList.toggle('hidden', tab !== 'text');
    document.getElementById('download-section').classList.toggle('hidden', tab !== 'download');
    document.getElementById('tab-file').classList.toggle('active', tab === 'file');
    document.getElementById('tab-text').classList.toggle('active', tab === 'text');
    document.getElementById('tab-download').classList.toggle('active', tab === 'download');
  }

  // ── Clipboard paste ────────────────────────────────────────────────────────  // Returns true for browser-generated generic names like "image.png"
  function _isGenericClipboardName(name) {
    return /^image\.(png|jpe?g|gif|webp|bmp)$/i.test(name ?? '');
  }
  function _onGlobalPaste(e) {
    // Don't intercept paste inside text inputs / textareas
    const tag = document.activeElement?.tagName?.toLowerCase();
    if (tag === 'input' || tag === 'textarea') return;

    // Only when the upload panel is visible
    const uploadPanel = document.getElementById('upload-panel');
    if (!uploadPanel || uploadPanel.classList.contains('hidden')) return;

    const cd = e.clipboardData;
    if (!cd) return;

    const files = [];

    if (cd.items) {
      for (const item of cd.items) {
        if (item.kind !== 'file') continue;
        const blob = item.getAsFile();
        if (!blob) continue;
        if (item.type.startsWith('image/') && _isGenericClipboardName(blob.name)) {
          // Screenshot or copied raw image — assign a timestamp-based name
          const ext  = item.type.split('/')[1] || 'png';
          const now  = new Date();
          const pad  = n => String(n).padStart(2, '0');
          const ts   = `${now.getFullYear()}${pad(now.getMonth()+1)}${pad(now.getDate())}_${pad(now.getHours())}${pad(now.getMinutes())}${pad(now.getSeconds())}`;
          files.push(new File([blob], `clipboard-image-${ts}.${ext}`, { type: item.type }));
        } else {
          // Real file from OS file explorer — keep original name
          files.push(blob);
        }
      }
    } else if (cd.files && cd.files.length) {
      files.push(...Array.from(cd.files));
    }

    if (!files.length) return;

    e.preventDefault();
    switchTab('file');
    uploadFiles(files);
  }

  // ── File upload ──────────────────────────────────────────────────────────────
  function onDragOver(e) { e.preventDefault(); document.getElementById('drop-zone').classList.add('drag-over'); }
  function onDragLeave() { document.getElementById('drop-zone').classList.remove('drag-over'); }

  function onDrop(e) {
    e.preventDefault();
    document.getElementById('drop-zone').classList.remove('drag-over');
    uploadFiles(Array.from(e.dataTransfer.files));
  }

  function onFileSelect(e) {
    uploadFiles(Array.from(e.target.files));
    e.target.value = '';
  }

  async function uploadFiles(files) {
    if (!files.length) return;
    const prog     = document.getElementById('upload-progress');
    const fill     = document.getElementById('progress-fill');
    const progText = document.getElementById('progress-text');
    prog.classList.remove('hidden');

    for (let i = 0; i < files.length; i++) {
      const f = files[i];
      fill.style.width     = Math.round((i / files.length) * 100) + '%';
      progText.textContent = `${t('uploading')} ${f.name}`;

      const fd = new FormData();
      fd.append('file', f);
      try {
        const r = await fetch('/api/items/file', { method: 'POST', body: fd });
        if (!r.ok) { toast(`Upload failed: ${f.name}`, 'error'); }
      } catch (e) { toast(t('serverError'), 'error'); }
    }

    fill.style.width     = '100%';
    progText.textContent = t('uploadOk');
    setTimeout(() => prog.classList.add('hidden'), 1500);
    toast(t('uploadOk'), 'success');
    await loadItems();
  }

  // ── URL fetch ─────────────────────────────────────────────────────────────────
  async function fetchUrl() {
    const urlInput = document.getElementById('url-input');
    const url = urlInput.value.trim();
    if (!url) return;

    const prog     = document.getElementById('url-progress');
    const fill     = document.getElementById('url-progress-fill');
    const progText = document.getElementById('url-progress-text');
    prog.classList.remove('hidden');
    fill.classList.add('progress-fill--indeterminate');
    progText.textContent = t('fetching');

    try {
      const r = await api('POST', '/api/items/url', { url });
      const data = await r.json();
      if (r.status === 413) { toast(t('fileTooLarge'), 'error'); return; }
      if (r.status === 502) { toast(data.message || t('fetchFailed'), 'error'); return; }
      if (!r.ok) { toast(t('serverError'), 'error'); return; }
      urlInput.value = '';
      toast(t('fetchOk'), 'success');
      await loadItems();
    } catch (e) {
      toast(t('serverError'), 'error');
    } finally {
      prog.classList.add('hidden');
      fill.classList.remove('progress-fill--indeterminate');
    }
  }

  // ── Text ─────────────────────────────────────────────────────────────────────
  async function sendText() {
    const content = document.getElementById('text-input').value;
    if (!content.trim()) return;

    try {
      const r = await api('POST', '/api/items/text', { content });
      if (r.ok) {
        document.getElementById('text-input').value = '';
        toast(t('textOk'), 'success');
        await loadItems();
      } else {
        toast(t('serverError'), 'error');
      }
    } catch (e) { toast(t('serverError'), 'error'); }
  }

  // ── Items list ────────────────────────────────────────────────────────────────
  async function loadItems() {
    try {
      const r = await fetch('/api/items');
      if (r.ok) {
        State.items = await r.json();
        renderItems();
      }
    } catch (e) { console.error('load items', e); }
  }

  function renderItems() {
    const list    = document.getElementById('items-list');
    const empty   = document.getElementById('items-empty');
    const auth    = State.session.isAuthenticated;
    const mode    = (State.session.securityMode || 'NoAuth').toLowerCase();
    const isAdmin       = auth || mode === 'noauth';
    const canTogglePublic = isAdmin && mode === 'mixed';

    if (!State.items.length) {
      _selection.clear();
      empty.classList.remove('hidden');
      list.innerHTML = '';
      _updateBatchToolbar();
      return;
    }
    // Remove IDs from selection that no longer exist
    const existingIds = new Set(State.items.map(i => i.id));
    for (const id of _selection) { if (!existingIds.has(id)) _selection.delete(id); }
    empty.classList.add('hidden');

    const TYPE_META = {
      'Text':     { iconName: 'file-text',     iconClass: 'icon--text',     canCopy: true,  canDownload: false, rowClass: 'item-row--text' },
      'File':     { iconName: 'folder',        iconClass: 'icon--file',     canCopy: false, canDownload: true,  rowClass: ''              },
      'Download': { iconName: 'globe',         iconClass: 'icon--download', canCopy: false, canDownload: true,  rowClass: 'item-row--download' },
    };
    const DEFAULT_META = { iconName: 'cloud-download', iconClass: 'icon--file', canCopy: false, canDownload: true, rowClass: '' };

    const rows = State.items.map(item => {
      const { iconName, iconClass, canCopy, canDownload, rowClass } = TYPE_META[item.type] ?? DEFAULT_META;
      const icon = `<dock-icon name="${iconName}" class="item-type-icon ${iconClass}"></dock-icon>`;

      // Content cell
      let contentCell = '';
      if (item.type === 'Text' && item.textContent) {
        const lines     = item.textContent.split('\n');
        const firstLine = lines[0].slice(0, 120);
        const hasMore   = lines.length > 1 || item.textContent.length > 120;
        contentCell = `
          <div class="text-preview" id="text-preview-${item.id}"
               onclick="App.toggleTextPreview('${item.id}')" title="${t('expand')}">${escHtml(firstLine)}${hasMore ? '…' : ''}</div>
          ${hasMore ? `<div class="text-full" id="text-full-${item.id}" style="display:none">${escHtml(item.textContent)}</div>` : ''}
          ${hasMore ? `<button class="btn-expand" id="text-tog-${item.id}" onclick="App.toggleTextPreview('${item.id}')">▼ ${t('expand')}</button>` : ''}`;
      } else {
        contentCell = `<div class="item-name">${escHtml(item.fileName)}</div>
                       ${item.type === 'Download' && item.sourceUrl
                         ? `<div class="item-source-url"><a href="${escHtml(item.sourceUrl)}" target="_blank" rel="noopener noreferrer">${escHtml(item.sourceUrl.length > 60 ? item.sourceUrl.slice(0,60) + '…' : item.sourceUrl)}</a></div>`
                         : ''}
                       <div class="item-size">${fmtSize(item.size)}</div>`;
      }

      // Actions
      let actions = '';
      if (canDownload) {
        actions += `<dock-icon name="cloud-download" class="action-icon action-icon--download" onclick="location.href='/api/items/${item.id}/download'" title="${t('download')}" role="button" tabindex="0"></dock-icon>`;
      }
      if (canCopy) {
        actions += `<dock-icon name="clipboard" class="action-icon action-icon--copy" onclick="App.copyText('${item.id}')" title="${t('copy')}" role="button" tabindex="0"></dock-icon>`;
      }
      if (isAdmin) {
        if (canTogglePublic) {
          const pubIcon  = item.isPublic ? 'lock-open' : 'lock';
          const pubClass = item.isPublic ? 'action-icon--unlock' : 'action-icon--lock';
          const pubLabel = item.isPublic ? t('makePrivate') : t('makePublic');
          actions += `<dock-icon name="${pubIcon}" class="action-icon ${pubClass}" onclick="App.togglePublic('${item.id}', ${!item.isPublic})" title="${pubLabel}" role="button" tabindex="0"></dock-icon>`;
        }
        actions += `<dock-icon name="trash" class="action-icon action-icon--delete" onclick="App.deleteItem('${item.id}')" title="${t('delete')}" role="button" tabindex="0"></dock-icon>`;
      }

      return `
        <tr class="item-row${rowClass ? ' ' + rowClass : ''}" data-id="${item.id}">
          ${isAdmin ? `<td class="col-select"><input type="checkbox" class="row-cb" ${_selection.has(item.id) ? 'checked' : ''} onchange="App.toggleSelect('${item.id}', this.checked)" /></td>` : ''}
          <td class="col-type">${icon}</td>
          <td class="col-content">${contentCell}</td>
          <td class="col-time">${fmtDate(item.createdAt)}</td>
          <td class="col-actions"><div class="item-actions">${actions}</div></td>
        </tr>`;
    }).join('');

    list.innerHTML = `
      <table class="items-table">
        <thead>
          <tr>
            ${isAdmin ? `<th class="col-select"><input type="checkbox" id="select-all-cb" onchange="App.toggleSelectAll(this.checked)" /></th>` : ''}
            <th></th>
            <th>${t('colContent')}</th>
            <th>${t('colTime')}</th>
            <th>${t('colActions')}</th>
          </tr>
        </thead>
        <tbody>${rows}</tbody>
      </table>`;
    _updateBatchToolbar();
  }

  function toggleTextPreview(id) {
    const full    = document.getElementById(`text-full-${id}`);
    const preview = document.getElementById(`text-preview-${id}`);
    const btn     = document.getElementById(`text-tog-${id}`);
    if (!full) return;
    const expanded = full.style.display === 'block';
    full.style.display    = expanded ? 'none'  : 'block';
    preview.style.display = expanded ? 'block' : 'none';
    if (btn) btn.textContent = expanded ? `▼ ${t('expand')}` : `▲ ${t('collapse')}`;
  }

  // ── Batch selection ──────────────────────────────────────────────────────────────
  function _updateBatchToolbar() {
    const toolbar = document.getElementById('batch-toolbar');
    if (!toolbar) return;
    const n    = _selection.size;
    const mode = (State.session.securityMode || 'NoAuth').toLowerCase();
    toolbar.classList.toggle('hidden', n === 0);
    const countEl = document.getElementById('batch-count');
    if (countEl) countEl.textContent = t('selectedCount').replace('{n}', n);
    // Lock/unlock only make sense in mixed mode
    const showPublicBtns = mode === 'mixed';
    toolbar.querySelectorAll('.batch-pub-btn').forEach(el => el.classList.toggle('hidden', !showPublicBtns));
    const cb = document.getElementById('select-all-cb');
    if (cb) {
      cb.checked       = n > 0 && n === State.items.length;
      cb.indeterminate = n > 0 && n < State.items.length;
    }
  }

  function toggleSelect(id, checked) {
    if (checked) _selection.add(id);
    else _selection.delete(id);
    _updateBatchToolbar();
  }

  function toggleSelectAll(checked) {
    if (checked) State.items.forEach(i => _selection.add(i.id));
    else _selection.clear();
    renderItems();
  }

  async function batchDelete() {
    const ids = [..._selection];
    if (!ids.length) return;
    if (!confirm(t('confirmBatchDelete').replace('{n}', ids.length))) return;
    for (const id of ids) {
      try { await api('DELETE', `/api/items/${id}`); } catch (e) { /* continue */ }
    }
    _selection.clear();
    toast(t('batchDeleteOk'), 'success');
    await loadItems();
  }

  async function batchSetPublic(isPublic) {
    const ids = [..._selection];
    if (!ids.length) return;
    for (const id of ids) {
      try { await api('POST', `/api/items/${id}/public`, { isPublic }); } catch (e) { /* continue */ }
    }
    _selection.clear();
    toast(isPublic ? t('batchPublicOk') : t('batchPrivateOk'), 'success');
    await loadItems();
  }

  async function copyText(id) {
    try {
      const r = await fetch(`/api/items/${id}/text`);
      if (!r.ok) { toast(t('serverError'), 'error'); return; }
      await navigator.clipboard.writeText(await r.text());
      toast(t('copied'), 'success');
    } catch (e) { toast(t('serverError'), 'error'); }
  }

  async function deleteItem(id) {
    if (!confirm(t('confirmDelete'))) return;
    try {
      const r = await api('DELETE', `/api/items/${id}`);
      if (r.ok) { toast(t('deleteOk'), 'success'); await loadItems(); }
      else toast(t('serverError'), 'error');
    } catch (e) { toast(t('serverError'), 'error'); }
  }

  async function togglePublic(id, isPublic) {
    try {
      const r = await api('POST', `/api/items/${id}/public`, { isPublic });
      if (r.ok) await loadItems();
      else toast(t('serverError'), 'error');
    } catch (e) { toast(t('serverError'), 'error'); }
  }

  // ── Utilities ─────────────────────────────────────────────────────────────────
  function api(method, url, body) {
    return fetch(url, {
      method,
      headers: body ? { 'Content-Type': 'application/json' } : {},
      body:    body ? JSON.stringify(body) : undefined,
    });
  }

  function fmtSize(bytes) {
    if (bytes < 1024)     return `${bytes} ${t('bytes')}`;
    if (bytes < 1024**2)  return `${(bytes/1024).toFixed(1)} ${t('kb')}`;
    if (bytes < 1024**3)  return `${(bytes/1024**2).toFixed(1)} ${t('mb')}`;
    return `${(bytes/1024**3).toFixed(2)} ${t('gb')}`;
  }

  function fmtDate(unix) {
    const d = new Date(unix * 1000);
    const pad = n => String(n).padStart(2, '0');
    return `${d.getFullYear()}-${pad(d.getMonth()+1)}-${pad(d.getDate())} ${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`;
  }

  function escHtml(s) {
    return s.replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;')
            .replace(/"/g,'&quot;').replace(/'/g,'&#39;');
  }

  let _toastTimer;
  function toast(msg, type = '') {
    const el = document.getElementById('toast');
    el.textContent = msg;
    el.className   = `toast${type ? ' ' + type : ''}`;
    el.classList.remove('hidden');
    clearTimeout(_toastTimer);
    _toastTimer = setTimeout(() => el.classList.add('hidden'), 3000);
  }

  // ── Public API ────────────────────────────────────────────────────────────────
  return {
    init, onLangChange, toggleTheme,
    login, logout, switchTab,
    onDragOver, onDragLeave, onDrop, onFileSelect,
    sendText, fetchUrl, loadItems,
    copyText, deleteItem, togglePublic, toggleTextPreview,
    toggleSelect, toggleSelectAll, batchDelete, batchSetPublic,
  };
})();

// Boot
document.addEventListener('DOMContentLoaded', async () => {
  await App.init();
  await App.loadItems();
});

