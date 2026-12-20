'use strict';
(() => {
  const $ = (s, root = document) => root.querySelector(s);
  const $$ = (s, root = document) => [...root.querySelectorAll(s)];
  const icons = {
    sun: '<circle cx="12" cy="12" r="4"/><path d="M12 1v2m0 18v2M1 12h2m18 0h2M4.2 4.2l1.4 1.4m12.8 12.8 1.4 1.4m0-15.6-1.4 1.4M5.6 18.4l-1.4 1.4"/>',
    overview: '<path d="M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 14h7v7h-7z"/>',
    diagonal: '<path d="M5 19 19 5M6 5h13v13"/>',
    monitor: '<rect x="2" y="3" width="20" height="14" rx="2"/><path d="M8 21h8m-6-4v4m4-4v4"/>',
    arrowRight: '<path d="M3 12h17m-7-7 7 7-7 7"/>',
    arrowUp: '<path d="M12 20V4m-6 6 6-6 6 6"/>',
    arrowDown: '<path d="M12 4v16m-6-6 6 6 6-6"/>',
    layout: '<rect x="2.5" y="3" width="19" height="18" rx="2"/><path d="M10 3v18m0-9h11"/>',
    keyboard: '<rect x="1.5" y="5" width="21" height="14" rx="3"/><path d="M5 9h1m3 0h1m3 0h1m3 0h1M5 12h1m3 0h1m3 0h1m3 0h1M7 15h10"/>',
    settings: '<path d="M12 2 9 3l-.5 2-2 .9-2-.5L2 9l1.5 1.5v3L2 15l2.5 3.6 2-.5 2 .9L9 21l3 1 3-1 .5-2 2-.9 2 .5L22 15l-1.5-1.5v-3L22 9l-2.5-3.6-2 .5-2-.9L15 3Z"/><circle cx="12" cy="12" r="3.5"/>',
    help: '<circle cx="12" cy="12" r="9.5"/><path d="M9.5 8.5a2.5 2.5 0 0 1 5 .5c0 2-2.5 2-2.5 4m0 3v.1"/>',
    link: '<path d="M9 7H7a5 5 0 0 0 0 10h2m6-10h2a5 5 0 0 1 0 10h-2M8 12h8"/>',
    refresh: '<path d="M20 4v6h-6M20 10a8 8 0 1 0-.5 7"/>',
    search: '<circle cx="10.5" cy="10.5" r="6.5"/><path d="m15.5 15.5 5 5"/>',
    edit: '<path d="m4 16-1 5 5-1L20 8l-4-4zM14 6l4 4"/>',
    close: '<path d="m5 5 14 14m0-14L5 19"/>',
    exit: '<path d="M10 4H5a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h5m4-13 5 5-5 5M8 12h11"/>'
  };
  $$('[data-icon]').forEach(e => { e.innerHTML = '<svg viewBox="0 0 24 24" aria-hidden="true">' + icons[e.dataset.icon] + '</svg>'; });
  const host = window.chrome?.webview;
  const send = message => host?.postMessage(message);
  let state, currentPage = 'Overview', pageAnimations = [], toastTimer;
  if (host) document.body.classList.add('initializing');
  const safeText = (element, value) => { if (element && element.textContent !== String(value ?? '')) element.textContent = value ?? ''; };
  let language = 'KO', catalog = {}, fragments;
  const t = text => {
    text = String(text ?? '');
    if (language !== 'EN') return text;
    return Object.hasOwn(catalog, text) ? catalog[text] : text.replace(fragments, match => catalog[match]);
  };
  const localizedNodes = [], localizedAttributes = [];
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  while (walker.nextNode()) if (/[가-힣]/.test(walker.currentNode.nodeValue)) localizedNodes.push([walker.currentNode, walker.currentNode.nodeValue]);
  $$('[aria-label],[placeholder],[title]').forEach(e => ['aria-label','placeholder','title'].forEach(a => {
    const text = e.getAttribute(a); if (text && /[가-힣]/.test(text)) localizedAttributes.push([e,a,text]);
  }));
  function localize(next) {
    const changed = language !== next.language || !fragments;
    language = next.language || 'KO';
    if (!fragments) {
      catalog = next.translations || {};
      const escape = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
      fragments = new RegExp(Object.keys(catalog).filter(k=>k.length>1 && /[가-힣]/.test(k)).sort((a,b)=>b.length-a.length).map(escape).join('|'), 'g');
    }
    if (!changed) return;
    document.documentElement.lang = language === 'EN' ? 'en' : 'ko';
    localizedNodes.forEach(([node,text])=>{ node.nodeValue = t(text); });
    localizedAttributes.forEach(([e,a,text])=>e.setAttribute(a,t(text)));
    displayKey = ''; ddcKey = ''; updateSearch();
  }
  const field = (name, value) => send({ action: 'field', name, value });
  function notify(message) {
    safeText($('#toast'), t(message)); $('#toast').hidden = false;
    clearTimeout(toastTimer); toastTimer = setTimeout(() => { $('#toast').hidden = true; }, 5000);
  }
  function value(e, v) { if (document.activeElement !== e && !e.matches(':active')) e.value = v; }
  function range(e, v) { value(e, v); e.style.setProperty('--fill', (document.activeElement === e ? e.value : v) + '%'); }
  function animateNumber(e, target) {
    if (e._target === target) return;
    cancelAnimationFrame(e._frame);
    e._target = target;
    if (target === null) { e._value = null; safeText(e, '—'); return; }
    const from = Number(e._value ?? target);
    const reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;
    const start = performance.now();
    // A frame timestamp can predate a host message received during that frame.
    // Clamp both ends so a 0 → 100 change never produces a negative dot glyph.
    const frame = now => { const t = reduced ? 1 : Math.max(0, Math.min(1, (now - start) / 190)); e._value = from + (target - from) * (1 - Math.pow(1 - t, 3)); safeText(e, Math.round(e._value)); if (t < 1) e._frame = requestAnimationFrame(frame); };
    e._frame = requestAnimationFrame(frame);
  }
  // Repeat the same contour at nine offsets. Opacity is applied to the group in CSS.
  const contours = {
    monitor: '<path d="M30 34H132V94H30ZM81 94v13m-24 0h48"/>',
    portrait: '<path d="M55 20h50v76H55zM80 96v11m-22 0h44"/>',
    notebook: '<path d="M37 31h86v58H37zM37 89l-17 12h120l-17-12M20 101v4h120v-4m-71-6h22"/>',
    shield: '<path d="M80 17c12 11 24 15 40 18v17c0 26-16 44-40 56-24-12-40-30-40-56V35c16-3 28-7 40-18z"/>',
    layout: '<path d="M30 30h100v66H30zM68 30v66m0-36h62"/>',
    keys: '<path d="M34 38h65v55H34zM72 24h54v53M48 66h36m-12-12 12 12-12 12"/>'
  };
  function renderContour(element, name) {
    element.innerHTML = '<svg class="contour-art" viewBox="0 0 160 120" aria-hidden="true" focusable="false">' +
      Array.from({ length: 9 }, (_, i) => '<g transform="translate(' + ((i - 4) * 3.5) + ')">' + contours[name] + '</g>').join('') + '</svg>';
  }
  $$('[data-contour]').forEach(element => renderContour(element, element.dataset.contour));

  const editor = $('#brightnessDialog');
  const editMaster = $('#editMaster');
  const masterNumber = $('#masterNumber');
  const brightnessError = $('#brightnessError');
  const closeEditor = () => editor.close();
  editMaster.addEventListener('click', () => {
    if (editor.open || !state?.master.enabled) return;
    masterNumber.value = state.master.percent;
    safeText(brightnessError, '');
    editor.showModal();
    masterNumber.select();
  });
  $('#closeBrightness').addEventListener('click', closeEditor);
  editor.addEventListener('close', () => {
    if (editor.open || !showingSettings || currentPage !== 'Brightness') return;
    if (editMaster.disabled) focusSection();
    else editMaster.focus({ preventScroll: true });
  });
  let backdropPress = false;
  editor.addEventListener('pointerdown', e => { backdropPress = e.target === editor; });
  editor.addEventListener('click', e => { if (backdropPress && e.target === editor) closeEditor(); backdropPress = false; });
  masterNumber.addEventListener('input', () => safeText(brightnessError, ''));
  masterNumber.addEventListener('invalid', () => safeText(brightnessError, t('밝기는 0~100 사이의 정수로 입력하세요.')));
  $('#brightnessForm').addEventListener('submit', e => {
    e.preventDefault();
    if (!state?.master.enabled) return;
    send({ action: 'brightness', id: 'master', value: masterNumber.valueAsNumber });
    closeEditor();
  });

  function drawMaster(percent, enabled) {
    animateNumber($('#masterPercent'), enabled ? percent : null);
    range($('#masterRange'), percent);
    $('#masterRange').disabled = editMaster.disabled = !enabled;
    $('.unit', editMaster).hidden = !enabled;
    if (!enabled && editor.open) closeEditor();
  }
  function bindRange(input, id) {
    input.addEventListener('input', () => {
      input.style.setProperty('--fill', input.value + '%');
      send({ action: 'brightness', id, value: Number(input.value) });
    });
    let remainder = 0;
    input.addEventListener('wheel', e => {
      if (input.disabled || e.ctrlKey || e.altKey || e.shiftKey || e.metaKey) return;
      e.preventDefault();
      const delta = e.deltaY * (e.deltaMode === 1 ? 40 : e.deltaMode === 2 ? 120 : 1);
      if (Math.sign(delta) !== Math.sign(remainder)) remainder = 0;
      remainder += delta;
      const ticks = Math.trunc(remainder / 100); remainder -= ticks * 100;
      if (ticks) send({ action: 'step', id, value: Math.max(-100, Math.min(100, -ticks * 2)) });
    }, { passive: false });
  }
  bindRange($('#masterRange'), 'master');
  const quickBrightness = $('#quickBrightness'), quickProtection = $('#quickProtection');
  bindRange(quickBrightness, 'master');
  quickProtection.addEventListener('change', () => field('WatchEnabled', quickProtection.checked));
  const cards = new Map();
  function updateMonitors(monitors) {
    const container = $('#monitorCards');
    safeText($('#brightnessCount'), monitors.length ? monitorCount(monitors.length) : '');
    const displayCount = state.displays.length;
    safeText($('#overviewCount'), displayCount ? monitorCount(displayCount) :
      t(state.enabled.RefreshBrightness === false ? '모니터를 불러오는 중…' : '연결된 모니터가 없습니다.'));
    const focusCard = document.activeElement.closest('.monitor-card');
    if (!editor.open && focusCard && !monitors.some(m => cards.get(m.id) === focusCard && m.supported)) focusSection();
    if (!monitors.length) {
      let empty = $('.empty', container);
      if (!empty) {
        empty = document.createElement('article');
        empty.className = 'card empty';
        empty.setAttribute('role', 'status');
        container.replaceChildren(empty);
      }
      safeText(empty, t(state.enabled.RefreshBrightness === false ? '모니터를 불러오는 중…' : '연결된 모니터가 없습니다.'));
      cards.clear();
      return;
    }
    $('.empty', container)?.remove();
    for (const [id, card] of cards) if (!monitors.some(m => m.id === id)) { card.remove(); cards.delete(id); }
    monitors.forEach((m, index) => {
      let card = cards.get(m.id);
      if (!card) {
        card = document.createElement('article'); card.className = 'card monitor-card';
        card.innerHTML = '<div class="device-art" aria-hidden="true"></div><div class="monitor-heading"><div><div class="monitor-model"></div><h2 class="monitor-name"></h2></div><label class="monitor-linked" title="함께 조절 대상"><input type="checkbox" aria-label="함께 조절 대상"></label></div><div class="monitor-readout"><span class="ddc-label">DDC/CI</span><span class="monitor-percent"><span class="number"></span><small>%</small></span></div><div class="range-wrap"><input type="range" min="0" max="100" step="1"><div class="range-labels"><span>0%</span><span>100%</span></div></div><p class="monitor-error"></p>';
        $('input[type=checkbox]', card).addEventListener('change', e => send({ action: 'linked', id: m.id, value: e.target.checked }));
        bindRange($('input[type=range]', card), m.id); cards.set(m.id, card); container.append(card);
      }
      const number = m.primary ? 1 : monitors.filter(x => !x.primary).findIndex(x => x.id === m.id) + 2;
      const name = monitors.length === 2 ? (index === 0 ? '왼쪽 모니터' : '오른쪽 모니터') : '모니터 ' + number;
      const art = $('.device-art', card), contourName = m.laptop ? 'notebook' : m.height > m.width ? 'portrait' : 'monitor';
      if (art.dataset.shape !== contourName) {
        art.dataset.shape = contourName;
        renderContour(art, contourName);
      }
      safeText($('.monitor-name', card), t(name));
      safeText($('.monitor-model', card), m.name + ' · ' + t(m.height > m.width ? '세로' : '가로'));
      $('.monitor-linked', card).title = t('함께 조절 대상');
      $('input[type=checkbox]', card).checked = m.selected;
      $('input[type=checkbox]', card).disabled = !m.supported;
      $('input[type=checkbox]', card).setAttribute('aria-label', t(name) + ' · ' + t('함께 조절 대상'));
      const slider = $('input[type=range]', card); slider.disabled = !m.supported; slider.setAttribute('aria-label', t(name) + ' · ' + t('밝기')); range(slider, m.percent);
      if (m.supported) animateNumber($('.number', card), m.percent);
      $('.monitor-percent', card).hidden = !m.supported;
      card.classList.toggle('ddc-unavailable', !m.supported);
      safeText($('.monitor-error', card), t(m.status || (m.supported ? '' : 'DDC/CI 연결을 확인하세요.')));
      $('.monitor-error', card).hidden = !$('.monitor-error', card).textContent;
      safeText($('.ddc-label', card), m.supported ? 'DDC/CI' : t(m.status === 'DDC/CI 밝기 지원 확인 중…' ? '확인 중…' : 'DDC/CI 사용 불가'));
      // Keep physical order after a display is inserted to the left of existing cards.
      if (container.children[index] !== card) container.insertBefore(card, container.children[index] || null);
    });
  }
  function monitorCount(count) {
    return language === 'EN' ? count + (count === 1 ? ' monitor' : ' monitors') : '모니터 ' + count + '대';
  }
  let displayKey = '';
  function updateDisplays(displays) {
    const map = $('#displayMap'), choices = $('#displayChoices');
    const { clientWidth, clientHeight } = map;
    const key = JSON.stringify([clientWidth, clientHeight, displays]);
    if (key === displayKey) return;
    displayKey = key;
    const focused = document.activeElement;
    const restoreIn = map.contains(focused) ? map : choices.contains(focused) ? choices : null;
    const focusedId = focused.dataset.display;
    map.replaceChildren(); choices.replaceChildren();
    const selected = displays.filter(d => d.selected).length;
    safeText($('#selectionCount'), displays.length ? (language === 'EN' ? selected + ' selected' : selected + '대 선택') : '');
    if (!displays.length) {
      map.textContent = t('연결된 모니터가 없습니다.');
      if (restoreIn) focusSection();
      return;
    }
    const left = Math.min(...displays.map(d => d.x)), top = Math.min(...displays.map(d => d.y));
    const width = Math.max(...displays.map(d => d.x + d.width)) - left, height = Math.max(...displays.map(d => d.y + d.height)) - top;
    const scale = Math.min(Math.max(1, map.clientWidth - 32) / width, Math.max(1, map.clientHeight - 32) / height);
    displays.forEach(d => {
      const button = document.createElement('button'); button.className = d.selected ? 'selected' : ''; button.textContent = d.number; button.setAttribute('aria-label', t('모니터') + ' ' + d.number + (d.primary ? t(' 기본') : '')); button.setAttribute('aria-pressed', d.selected);
      button.dataset.display = d.id;
      Object.assign(button.style, { left: (map.clientWidth - width * scale) / 2 + (d.x - left) * scale + 'px', top: (map.clientHeight - height * scale) / 2 + (d.y - top) * scale + 'px', width: Math.max(20, d.width * scale - 4) + 'px', height: Math.max(20, d.height * scale - 4) + 'px' });
      button.addEventListener('click', () => send({ action: 'display', id: d.id, value: !d.selected })); map.append(button);
      const choice = document.createElement('button'); choice.className = d.selected ? 'selected' : ''; choice.textContent = t('모니터') + ' ' + d.number; choice.setAttribute('aria-pressed', d.selected); choice.dataset.display = d.id; choice.addEventListener('click', () => button.click()); choices.append(choice);
    });
    if (restoreIn) ($$('button', restoreIn).find(button => button.dataset.display === focusedId) || $('button', restoreIn)).focus({ preventScroll: true });
  }
  new ResizeObserver(() => {
    if (state && currentPage === 'Protection') updateDisplays(state.displays);
  }).observe($('#displayMap'));
  let ddcKey = '';
  function updateDdc({ monitors, displays, enabled }) {
    const numbers = new Map(displays.map(d => [d.id.toUpperCase(), d.number]));
    const rows = monitors.map(({ id, device, name, supported, status, peakNits, fullFrameNits, capabilities }) => {
      const number = numbers.get(device.toUpperCase());
      const support = supported ? 'DDC/CI 지원'
        : status === 'DDC/CI 밝기 지원 확인 중…' ? '확인 중…' : 'DDC/CI 사용 불가';
      return { id, device, number, name, support, status: supported ? '' : status, peakNits, fullFrameNits, capabilities };
    });
    const empty = enabled.RefreshBrightness === false ? '모니터를 불러오는 중…' : '연결된 모니터가 없습니다.';
    const key = JSON.stringify([rows, empty]);
    if (key === ddcKey) return;
    ddcKey = key;
    const root = $('#ddcDetails');
    const active = document.activeElement.closest('.ddc-monitor');
    const existing = new Map($$('.ddc-monitor', root).map(detail => [detail.dataset.monitor, detail]));
    $('.message', root)?.remove();
    const live = new Set(rows.map(row => row.id));
    for (const [id, detail] of existing) if (!live.has(id)) detail.remove();
    rows.forEach((row, index) => {
      let detail = existing.get(row.id);
      if (!detail) {
        detail = document.createElement('details');
        detail.className = 'ddc-monitor';
        detail.dataset.monitor = row.id;
        detail.innerHTML = '<summary><span class="ddc-monitor-title"><strong></strong><span class="ddc-monitor-status"></span></span></summary><ul class="help-list" role="list"></ul>';
      }
      if (root.children[index] !== detail) root.insertBefore(detail, root.children[index] || null);
      const rowKey = JSON.stringify([language, row]);
      if (detail.dataset.key === rowKey) return;
      detail.dataset.key = rowKey;
      safeText($('.ddc-monitor-title strong', detail), row.number ? t('모니터') + ' ' + row.number + ' · ' + row.name : row.name);
      safeText($('.ddc-monitor-status', detail), t(row.support));
      const list = $('ul', detail);
      list.replaceChildren();
      const add = (label, content, note) => {
        const item = document.createElement('li'), heading = document.createElement('strong');
        heading.textContent = t(label) + ': ';
        item.append(heading, content);
        if (note) {
          const explanation = document.createElement('span');
          explanation.className = 'ddc-note';
          explanation.textContent = t(note);
          item.append(explanation);
        }
        list.append(item);
      };
      if (row.status) add('밝기 지원', t(row.status));
      const device = document.createElement('code');
      device.textContent = row.device;
      add('Windows 장치 이름', device, 'Windows가 연결된 화면에 붙인 이름입니다. 앱에 표시되는 모니터 번호와 별개입니다.');
      const luminance = nits => nits > 0 ? nits + ' nit' : t('알 수 없음');
      add('휘도 정보', t('피크 휘도') + ' ' + luminance(row.peakNits) + ' · ' + t('전체 화면 휘도') + ' ' + luminance(row.fullFrameNits),
        'Windows가 보고한 값입니다. 현재 밝기의 실측값은 아닙니다.');
      if (row.capabilities) {
        const raw = document.createElement('pre');
        raw.textContent = row.capabilities;
        add('DDC/CI 지원 정보', raw);
      }
    });
    if (rows.length === 0) {
      const message = document.createElement('p');
      message.className = 'message';
      message.setAttribute('role', 'status');
      message.textContent = t(empty);
      root.append(message);
    }
    if (active && document.activeElement !== $('summary', active)) {
      const refresh = $('[data-button=BrightnessCapabilities]');
      const fallback = refresh.disabled ? $('[data-button=Diagnose]') : refresh;
      (active.isConnected ? $('summary', active) : fallback).focus({ preventScroll: true });
    }
  }
  const layoutActions = { Left:'왼쪽', Up:'위쪽', Right:'오른쪽', Down:'아래쪽', Center:'중앙 배치', Scale:'크기 순환' };
  const modifierName = mask => [[2,'Ctrl'],[1,'Alt'],[4,'Shift'],[8,'Win']].filter(([bit])=>mask & bit).map(([,name])=>name).join(' + ');
  const keyName = key => ({8:'Backspace',33:'Page Up',34:'Page Down',35:'End',36:'Home',37:'←',38:'↑',39:'→',40:'↓',45:'Insert',46:'Delete'}[key] || (key>=112 ? 'F'+(key-111) : String.fromCharCode(key)));
  const keyOptions = [8,33,34,35,36,37,38,39,40,45,46,...Array.from({length:10},(_,i)=>48+i),...Array.from({length:26},(_,i)=>65+i),...Array.from({length:12},(_,i)=>112+i)];
  const shortcutLabel = binding => modifierName(binding.modifiers) + ' + ' + keyName(binding.key);
  let layoutEditorLanguage;
  function updateLayoutShortcuts(next) {
    if (!next.layoutShortcuts) return;
    const root = $('#layoutShortcutRows');
    if (layoutEditorLanguage !== language) {
      layoutEditorLanguage = language; root.replaceChildren();
      Object.entries(layoutActions).forEach(([action,title]) => {
        const row=document.createElement('div'); row.className='layout-shortcut-row'; row.dataset.action=action;
        const label=document.createElement('span');label.textContent=t(title);
        const modifiers=document.createElement('select'), key=document.createElement('select');
        modifiers.id='layoutModifiers'+action;key.id='layoutKey'+action;
        modifiers.setAttribute('aria-label', t(title)+' · '+t('보조키 선택'));key.setAttribute('aria-label',t(title)+' · '+t('키 선택'));
        modifiers.append(...[8,2,1,6,3,5,9,10,12,7,11,13,14,15].map(v=>new Option(modifierName(v),v)));
        key.append(...keyOptions.map(v=>new Option(keyName(v),v)));
        const change=()=>send({action:'layoutShortcut',name:action,modifiers:Number(modifiers.value),key:Number(key.value)});
        modifiers.addEventListener('change',change);key.addEventListener('change',change);
        row.append(label,modifiers,key);root.append(row);
      });
    }
    next.layoutShortcuts.forEach(b=>{value($('#layoutModifiers'+b.action),b.modifiers);value($('#layoutKey'+b.action),b.key);});
    const applied=next.appliedShortcuts;
    if (applied) {
      const directions=applied.filter(b=>['Left','Up','Right','Down'].includes(b.action));
      safeText($('#directionKeys'), directions.every(b=>b.modifiers===8 && b.key==={Left:37,Up:38,Right:39,Down:40}[b.action]) ? 'Win + ↑ ↓ ← →' : directions.map(shortcutLabel).join(' · '));
      safeText($('#scaleKeys'),shortcutLabel(applied.find(b=>b.action==='Scale')));
      safeText($('#centerKeys'),shortcutLabel(applied.find(b=>b.action==='Center'))+' · 16:9');
    }
  }
  $('#resetLayoutShortcuts').addEventListener('click',()=>send({action:'resetLayoutShortcuts'}));
  function applyState(next) {
    state = next; window.monitorShadeState = state; localize(state); updateLayoutShortcuts(state);
    document.body.classList.toggle('light', state.palette.light);
    document.body.classList.toggle('glass', state.glass);
    document.body.classList.toggle('windows-font', state.font === 'MalgunGothic');
    document.body.classList.toggle('pretendard-font', state.font === 'Pretendard');
    document.body.classList.toggle('high-contrast', state.highContrast);
    document.body.classList.remove('initializing');
    document.body.dataset.ready = '';
    safeText($('#version'), state.version + (state.preview ? t(' · 미리보기') : ''));
    $$('.nav').forEach(button => button.setAttribute('aria-label', t(pageNames[button.dataset.page])));
    updateSectionNavigation();
    $$('[data-field]').forEach(e => {
      const setting = state.fields[e.id];
      if (setting === undefined) return;
      if (e.tagName === 'SELECT') {
        const key = language + JSON.stringify(setting.options);
        const replaced = e.dataset.options !== key;
        if (replaced) { e.replaceChildren(...setting.options.map((s, i) => new Option(t(s), i))); e.dataset.options = key; }
        if (replaced || document.activeElement !== e) e.value = String(setting.value);
      } else if (e.type === 'checkbox' || e.type === 'radio') e.checked = setting;
      else value(e, setting);
    });
    $$('[data-message]').forEach(e => safeText(e, t(state.messages[e.dataset.message])));
    $$('[data-button]').forEach(e => { e.disabled = state.enabled[e.dataset.button] === false; });
    const maximize = $('[data-caption=maximize]'); maximize.setAttribute('aria-label', t(state.maximized ? '이전 크기로' : '최대화')); maximize.title = maximize.getAttribute('aria-label');
    const maximizeSvg = state.maximized ? '<path d="M5 3h8v8m-8-6h6v8H3V5Z"/>' : '<rect x="3.5" y="3.5" width="9" height="9" rx=".5"/>';
    if ($('svg', maximize).innerHTML !== maximizeSvg) $('svg', maximize).innerHTML = maximizeSvg;
    drawMaster(state.master.percent, state.master.enabled); updateMonitors(state.monitors);
    range(quickBrightness, state.master.percent);
    quickBrightness.disabled = !state.master.enabled;
    safeText($('#quickBrightnessValue'), state.master.enabled ? state.master.percent + '%' : '—');
    quickProtection.disabled = false;
    quickProtection.checked = state.fields.WatchEnabled;
    safeText($('#quickProtectionStatus'), t(state.messages.Status));
    updateDisplays(state.displays);
    safeText($('#licenses'), state.licenses); updateDdc(state);
  }
  const workspace = $('.workspace'), track = $('.workspace-track');
  const welcome = $('#welcome'), settingsShell = $('#settingsShell'), main = $('#main');
  const openingButton = $('#openDisplaySettings');
  const welcomeArt = $('.welcome-art svg'), brightnessArt = $('[data-destination=Brightness] .module-art svg');
  const previousSection = $('#previousSection'), nextSection = $('#nextSection'), overviewSection = $('#overviewSection');
  const captionSection = $('#captionSection'), captionNames = {
    Brightness: 'Brightness', Protection: 'Protection',
    Layout: 'Layout', Shortcuts: 'Shortcuts', General: 'Settings', Help: 'Help'
  };
  const sections = $$('.nav').map(button => button.dataset.page);
  const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
  let showingSettings = false, progress = 0, settling, slideAnimations = [], wheelTimer = 0, touch;
  let wheelSlideTarget, wheelPageMotion;
  let entryArt;
  let captionMotion = [];
  function updateCaption(animate = true) {
    const next = shownCaption();
    if (captionSection.textContent === next) return;
    captionMotion.forEach(animation => animation.cancel());
    captionMotion = [];
    const previous = captionSection.textContent;
    captionSection.textContent = next;
    if (!animate || reducedMotion.matches || document.hidden) return;
    const outgoing = document.createElement('span');
    outgoing.textContent = previous;
    outgoing.setAttribute('aria-hidden', 'true');
    captionSection.before(outgoing);
    const duration = 240, easing = 'cubic-bezier(.22,.75,.28,1)';
    const previousLabel = outgoing.animate([{ opacity: 1, transform: 'translateY(0)' },
      { opacity: 0, transform: 'translateY(-10px)' }], { duration: 155, easing, fill: 'both' });
    const currentLabel = captionSection.animate([{ opacity: 0, transform: 'translateY(11px)' },
      { opacity: 1, transform: 'translateY(0)' }], { duration, easing, fill: 'both' });
    const animations = [previousLabel, currentLabel];
    captionMotion = animations;
    Promise.allSettled(animations.map(animation => animation.finished)).then(() => {
      outgoing.remove();
      animations.forEach(animation => animation.cancel());
      if (captionMotion === animations) captionMotion = [];
    });
  }
  function shownCaption() {
    if (showingSettings && currentPage === 'Overview') return 's.';
    return '\u00a0' + (showingSettings ? captionNames[currentPage] : 'Manager') + '.';
  }
  const wheelCommitDistance = 48;
  const wheelGestureGap = 95;
  let landingWheelDistance = 0, sectionWheelTimer = 0, sectionWheelDistance = 0;
  const clampProgress = n => Math.max(0, Math.min(1, n));
  const travel = n => 'translateY(' + (-100 * n) + '%)';
  const activeSection = () => document.getElementById(currentPage);
  const atEdge = (page, direction) => direction < 0
    ? page.scrollTop <= 1
    : page.scrollHeight - page.clientHeight - page.scrollTop <= 1;
  const isEditing = target => target.closest('input, select, textarea, [contenteditable], #settingsSidebar, #licenses');
  const adjacentSection = direction => sections[sections.indexOf(currentPage) + direction];
  function updateSectionNavigation() {
    const previous = adjacentSection(-1), next = adjacentSection(1);
    safeText($('span', previousSection), t(previous ? pageNames[previous] : '첫 화면'));
    safeText($('span', nextSection), next ? t(pageNames[next]) : '');
    nextSection.hidden = !next;
    overviewSection.hidden = currentPage === 'Overview';
  }
  function focusSection() {
    const heading = $('h1', activeSection());
    heading.tabIndex = -1;
    heading.focus({ preventScroll: true });
  }
  function stepSection(direction, byWheel = false) {
    const next = adjacentSection(direction);
    if (next) return selectPage(next, direction, byWheel);
    if (direction < 0) return settleSlide(false, byWheel);
  }
  previousSection.addEventListener('click', () => stepSection(-1));
  nextSection.addEventListener('click', () => stepSection(1));
  overviewSection.addEventListener('click', async () => {
    const origin = currentPage;
    await selectPage('Overview');
    if (currentPage === 'Overview') {
      const destination = $('[data-destination="' + origin + '"]');
      destination?.focus({ preventScroll: true });
    }
  });
  $$('[data-destination]').forEach(button => button.addEventListener('click', async () => {
    const page = button.dataset.destination;
    await selectPage(page);
    if (currentPage === page) focusSection();
  }));
  function resetSectionWheel() {
    clearTimeout(sectionWheelTimer);
    sectionWheelTimer = 0;
    sectionWheelDistance = 0;
  }
  function prepareSlide() {
    if (!welcome.hidden) return;
    welcome.hidden = false;
    track.style.transform = travel(1);
  }
  function visualProgress() {
    if (welcome.hidden) return Number(showingSettings);
    const transform = getComputedStyle(track).transform;
    return transform === 'none' ? 0 : clampProgress(-new DOMMatrixReadOnly(transform).m42 / workspace.clientHeight);
  }
  function contourBounds(svg) {
    const { left, top, width, height } = svg.getBoundingClientRect();
    const ratio = svg.viewBox.baseVal.width / svg.viewBox.baseVal.height;
    const artWidth = Math.min(width, height * ratio);
    const artHeight = artWidth / ratio;
    return { left: left + (width - artWidth) / 2, top: top + (height - artHeight) / 2,
      width: artWidth, height: artHeight };
  }
  function prepareEntryArt() {
    if (entryArt || reducedMotion.matches || currentPage !== 'Overview') return;
    const bounds = workspace.getBoundingClientRect();
    const source = contourBounds(welcomeArt);
    const target = contourBounds(brightnessArt);
    const offset = visualProgress() * bounds.height;
    const targetY = target.top - bounds.top + offset - bounds.height;
    if (target.width <= 0 || targetY >= bounds.height || targetY + target.height <= 0) return;
    const clone = welcomeArt.cloneNode(true);
    clone.classList.add('entry-art');
    Object.assign(clone.style, { left: source.left - bounds.left + 'px',
      top: source.top - bounds.top + offset + 'px', width: source.width + 'px', height: source.height + 'px' });
    workspace.append(clone);
    entryArt = {
      element: clone,
      dx: target.left - source.left,
      dy: targetY - (source.top - bounds.top + offset),
      scale: Math.min(target.width / source.width, target.height / source.height),
      opacity: Number(getComputedStyle(welcomeArt).opacity) * Number(getComputedStyle(welcomeArt.parentElement).opacity),
      targetOpacity: Number(getComputedStyle(brightnessArt.parentElement).opacity)
    };
    // Establish the current pose before enabling wheel follow transitions.
    applyEntryArt(offset / bounds.height);
    workspace.dataset.entryMotion = '';
    clone.getBoundingClientRect();
  }
  function entryArtPose(amount) {
    const x = entryArt.dx * amount, y = entryArt.dy * amount;
    const scale = 1 + (entryArt.scale - 1) * amount;
    return { transform: 'translate(' + x + 'px,' + y + 'px) scale(' + scale + ')',
      opacity: entryArt.opacity + (entryArt.targetOpacity - entryArt.opacity) * amount };
  }
  function applyEntryArt(amount) {
    if (!entryArt) return;
    const pose = entryArtPose(amount);
    entryArt.element.style.transform = pose.transform;
    entryArt.element.style.opacity = pose.opacity;
  }
  function clearEntryArt() {
    if (!entryArt) return;
    entryArt.element.remove();
    entryArt = null;
    delete workspace.dataset.entryMotion;
  }
  function moveSlide(next) {
    prepareSlide();
    prepareEntryArt();
    progress = clampProgress(next);
    if (!reducedMotion.matches) {
      track.style.transform = travel(progress);
      applyEntryArt(progress);
    }
  }
  async function settleSlide(showSettings, byWheel = false) {
    if (settling && !(byWheel && wheelSlideTarget !== undefined && wheelSlideTarget !== showSettings)) return settling;
    clearTimeout(wheelTimer);
    wheelTimer = 0;
    landingWheelDistance = 0;
    touch = null;
    const destination = Number(showSettings);
    const changed = showingSettings !== showSettings;
    const start = visualProgress();
    let from = getComputedStyle(track).transform;
    if (slideAnimations.length) {
      if (entryArt) {
        const shape = getComputedStyle(entryArt.element);
        const opacity = shape.opacity, transform = shape.transform;
        entryArt.element.style.opacity = opacity;
        entryArt.element.style.transform = transform;
      }
      track.style.transform = from;
      slideAnimations.forEach(animation => animation.cancel());
      slideAnimations = [];
      settling = null;
    }
    wheelSlideTarget = byWheel ? showSettings : undefined;
    if (!reducedMotion.matches && Math.abs(start - destination) > .002) {
      prepareSlide();
      prepareEntryArt();
      // Read the actual starting transform after the hidden landing is reinserted.
      from = getComputedStyle(track).transform;
      const options = { duration: 140 + 220 * Math.abs(destination - start), easing: 'cubic-bezier(.22,.75,.28,1)', fill: 'forwards' };
      const animations = [track.animate(
        [{ transform: from === 'none' ? travel(start) : from }, { transform: travel(destination) }], options
      )];
      if (entryArt) {
        const pose = entryArtPose(destination);
        const shape = getComputedStyle(entryArt.element);
        animations.push(entryArt.element.animate(
          [{ transform: shape.transform, opacity: shape.opacity }, { transform: pose.transform, opacity: pose.opacity }], options
        ));
      }
      track.classList.remove('follow-wheel');
      slideAnimations = animations;
      settling = Promise.allSettled(animations.map(animation => animation.finished)).then(() => {
        if (slideAnimations !== animations) return;
        finishSlide(showSettings, changed);
        animations.forEach(animation => animation.cancel());
        slideAnimations = [];
        settling = null;
        wheelSlideTarget = undefined;
      });
      return settling;
    }
    finishSlide(showSettings, changed);
    wheelSlideTarget = undefined;
  }
  function finishSlide(showSettings, changed) {
    progress = Number(showSettings);
    showingSettings = showSettings;
    welcome.hidden = showSettings;
    welcome.inert = showSettings;
    settingsShell.inert = !showSettings;
    workspace.dataset.view = showSettings ? 'settings' : 'welcome';
    updateCaption(changed);
    track.classList.remove('follow-wheel');
    track.style.removeProperty('transform');
    clearEntryArt();
    if (!changed || document.hidden) return;
    if (showSettings) focusSection();
    else openingButton.focus({ preventScroll: true });
  }
  async function openDisplaySettings() {
    if (settling) await settling;
    if (!showingSettings || wheelTimer || touch?.sliding) await settleSlide(true);
  }
  openingButton.addEventListener('click', openDisplaySettings);
  workspace.addEventListener('wheel', e => {
    if (e.defaultPrevented || e.ctrlKey || e.shiftKey || e.altKey || e.metaKey ||
        editor.open || isEditing(e.target) || Math.abs(e.deltaY) <= Math.abs(e.deltaX)) return;
    const direction = Math.sign(e.deltaY);
    const pixels = e.deltaY * (e.deltaMode === 1 ? 40 : e.deltaMode === 2 ? 168 : 1);
    if (settling || touch?.sliding) {
      e.preventDefault();
      if (wheelSlideTarget !== undefined && (direction > 0) !== wheelSlideTarget) settleSlide(direction > 0, true);
      return;
    }
    if (pageAnimations.length) {
      e.preventDefault();
      if (wheelPageMotion && direction !== wheelPageMotion.direction) selectPage(wheelPageMotion.from, direction, true);
      return;
    }
    if (showingSettings && !wheelTimer) {
      if (!atEdge(activeSection(), direction)) { resetSectionWheel(); return; }
      if (adjacentSection(direction)) {
        e.preventDefault();
        if (Math.sign(sectionWheelDistance) !== direction) resetSectionWheel();
        sectionWheelDistance += pixels;
        if (Math.abs(sectionWheelDistance) >= wheelCommitDistance) {
          resetSectionWheel();
          stepSection(direction, true);
        } else {
          clearTimeout(sectionWheelTimer);
          sectionWheelTimer = setTimeout(resetSectionWheel, wheelGestureGap);
        }
        return;
      }
      if (direction > 0) return;
    }
    if (!wheelTimer && !showingSettings && e.deltaY < 0) return;
    e.preventDefault();
    landingWheelDistance += pixels * (showingSettings ? -1 : 1);
    if (landingWheelDistance >= wheelCommitDistance) {
      settleSlide(!showingSettings, true);
      return;
    }
    if (!wheelTimer) {
      prepareSlide();
      prepareEntryArt();
      // Establish the starting position before adding the short wheel easing.
      track.getBoundingClientRect();
      track.classList.add('follow-wheel');
    }
    moveSlide(progress + pixels / 168);
    clearTimeout(wheelTimer);
    wheelTimer = setTimeout(() => settleSlide(showingSettings, true), wheelGestureGap);
  }, { passive: false });
  workspace.addEventListener('touchstart', e => {
    if (e.touches.length !== 1) {
      if (touch?.sliding && !touch.section) settleSlide(showingSettings);
      touch = null;
      return;
    }
    if (settling || wheelTimer || pageAnimations.length || editor.open || isEditing(e.target)) return;
    const { clientX, clientY } = e.touches[0];
    touch = { x: clientX, y: clientY, sliding: false };
  }, { passive: true });
  workspace.addEventListener('touchmove', e => {
    if (!touch || e.touches.length !== 1 || !e.cancelable) return;
    const { clientX, clientY } = e.touches[0];
    const dy = touch.y - clientY;
    if (!touch.sliding) {
      if (Math.abs(dy) < 6) return;
      const direction = Math.sign(dy);
      if (Math.abs(dy) < Math.abs(clientX - touch.x) ||
          (showingSettings ? !atEdge(activeSection(), direction) || (direction > 0 && !adjacentSection(direction)) : dy <= 0)) {
        touch = null;
        return;
      }
      touch.sliding = true;
      touch.section = showingSettings && !!adjacentSection(direction);
      touch.direction = direction;
    }
    e.preventDefault();
    const distance = Math.min(260, workspace.clientHeight * .48);
    if (touch.section) touch.travel = dy * touch.direction;
    else moveSlide(Number(showingSettings) + dy / distance);
  }, { passive: false });
  workspace.addEventListener('touchend', () => {
    if (touch?.sliding) {
      if (!touch.section) settleSlide(progress >= .5);
      else if (touch.travel >= 52) stepSection(touch.direction);
    }
    touch = null;
  }, { passive: true });
  workspace.addEventListener('touchcancel', () => {
    if (touch?.sliding && !touch.section) settleSlide(showingSettings);
    touch = null;
  }, { passive: true });
  document.addEventListener('visibilitychange', () => {
    if (!document.hidden) return;
    // An incomplete wheel or touch gesture should never finish in the tray.
    clearTimeout(wheelTimer);
    wheelTimer = 0;
    landingWheelDistance = 0;
    touch = null;
    resetSectionWheel();
    track.classList.remove('follow-wheel');
    if (slideAnimations.length) slideAnimations.forEach(animation => animation.finish());
    else finishSlide(showingSettings, false);
    pageAnimations.forEach(animation => animation.finish());
  });
  window.addEventListener('resize', () => {
    if (slideAnimations.length) slideAnimations.forEach(animation => animation.finish());
    else if (wheelTimer || touch?.sliding) clearEntryArt();
    pageAnimations.forEach(animation => animation.finish());
  });
  document.addEventListener('keydown', e => {
    if (e.defaultPrevented || e.ctrlKey || e.altKey || e.metaKey || editor.open ||
        e.target.closest?.('.caption-actions') || (e.target instanceof Element && isEditing(e.target))) return;
    if (!showingSettings && ['ArrowDown', 'PageDown', 'End'].includes(e.key)) {
      e.preventDefault();
      openDisplaySettings();
    }
    const direction = ['ArrowUp', 'PageUp'].includes(e.key) ? -1 : ['ArrowDown', 'PageDown'].includes(e.key) ? 1 : 0;
    if (showingSettings && direction && atEdge(activeSection(), direction)) {
      e.preventDefault();
      if (!e.repeat && !pageAnimations.length && !settling) stepSection(direction);
    }
  });

  async function selectPage(page, scrollDirection = 0, byWheel = false) {
    if (page === currentPage || !sections.includes(page)) return;
    const previous = activeSection();
    const next = document.getElementById(page);
    const from = sections.indexOf(currentPage), to = sections.indexOf(page);
    const viewportHeight = main.clientHeight;
    const animate = !reducedMotion.matches && viewportHeight > 0;
    const previousTransform = pageAnimations.length ? getComputedStyle(previous).transform : 'none';
    const position = animate && previousTransform !== 'none'
      ? Math.max(0, Math.min(sections.length - 1, from - new DOMMatrixReadOnly(previousTransform).m42 / viewportHeight))
      : from;
    const distance = Math.abs(to - position);
    const activeAnimations = pageAnimations;
    activeAnimations.forEach(animation => animation.cancel());
    pageAnimations = [];
    wheelPageMotion = byWheel && animate ? { from: previous.id, direction: scrollDirection } : undefined;
    const panelIds = animate ? sections.slice(Math.floor(Math.min(position, to)), Math.ceil(Math.max(position, to)) + 1) : [page];
    $$('.page', main).forEach(panel => {
      panel.hidden = !panelIds.includes(panel.id);
      panel.inert = panel !== next;
      panel.classList.toggle('active', panel === next);
    });
    currentPage = page;
    // Follow the reading order across the shared edge between the sections.
    if (scrollDirection) next.scrollTop = scrollDirection > 0 ? 0 : next.scrollHeight;
    else if (previous.id === 'Overview' || next.id === 'Overview') next.scrollTop = 0;
    $$('.nav').forEach(b => { const active = b.dataset.page === page; b.classList.toggle('active', active); active ? b.setAttribute('aria-current', 'page') : b.removeAttribute('aria-current'); });
    updateSectionNavigation();
    updateCaption();
    if (page === 'Protection' && state) { displayKey = ''; updateDisplays(state.displays); }
    if (animate) {
      // The current on-screen position remains the origin when a new click interrupts travel.
      const options = { duration: Math.max(160, Math.min(560, 285 + (distance - 1) * 65)),
        easing: byWheel ? 'cubic-bezier(.26,.6,.25,1)' : 'cubic-bezier(.19,.86,.24,1)', fill: 'both' };
      const animations = panelIds.map(id => {
        const index = sections.indexOf(id);
        const start = (index - position) * viewportHeight;
        const end = (index - to) * viewportHeight;
        return document.getElementById(id).animate(
          [{ transform: 'translateY(' + start + 'px)' }, { transform: 'translateY(' + end + 'px)' }], options
        );
      });
      pageAnimations = animations;
      await Promise.allSettled(animations.map(animation => animation.finished));
      if (pageAnimations !== animations) return;
      animations.forEach(animation => animation.cancel());
      pageAnimations = [];
      wheelPageMotion = undefined;
    }
    $$('.page', main).forEach(panel => { panel.hidden = panel !== next; });
    if (scrollDirection && !document.hidden) focusSection();
    if (page !== 'Overview') send({ action: 'page', value: page });
  }
  window.monitorShadeNavigate = async page => {
    await openDisplaySettings();
    await selectPage(page);
  };
  const searchIndex = [
    ['Brightness','밝기 조절','DDC CI 모니터 밝기 brightness','masterRange'],
    ['Brightness','밝기 동기화','함께 조절 동시 sync','BrightnessSync'],
    ['Protection','감시할 모니터','화면 보호 화면보호기 검은 화면 OLED 대상','displayChoices'],
    ['Protection','자동 감시','항상 감시 자동 시작 켜기 끄기 automatic monitoring protection','WatchEnabled'],
    ['Protection','입력이 없으면 밝기 낮추기','마우스 키보드 유휴 밝기 검은 화면 black screen 자동 밝기 감소 idle dim brightness input','IdleDimEnabled'],
    ['Protection','대기 시간','초 분 시간 타이머 delay','Amount'],
    ['Protection','움직이는 배경화면','Lively 배경 무시','IgnoreWallpaper'],
    ['Protection','강제 검은 화면','F9 F10 가리기','ManualEnabled'],
    ['Layout','창 배치','윈도우 방향키 위 아래 왼쪽 오른쪽 windows','LayoutTitle'],
    ['Layout','창 크기 조절','Win Backspace 백스페이스 크기 확장 50 70 100','resizeFeature'],
    ['Shortcuts','창 배치 단축키','크기 조절 키 조합 변경 modifiers keys bindings layout shortcuts','layoutShortcutEditor'],
    ['General','언어','language English Korean KO EN 한국어 영어','Language'],
    ['Layout','중앙 창 너비','Win Delete Del 16:9 중앙 비율','CenterPercent'],
    ['Shortcuts','밝기 단축키','키보드 Alt F2 F3 보조키','BrightnessModifier'],
    ['Shortcuts','Windows 밝기 및 키보드 밝기 키 연동','Fn 미디어 키 화면 밝기 display brightness keys windows hardware','WindowsBrightnessEnabled'],
    ['Shortcuts','밝기 조절 간격','증가 감소 단계 step','BrightnessStep'],
    ['General','테마','시스템 라이트 다크 시간별 색상 아침 낮 저녁 밤 디자인 theme','AppearanceMode'],
    ['General','한글 글꼴','SUIT Pretendard 프리텐다드 맑은 고딕 폰트 font','KoreanFont'],
    ['General','창 뒤 배경 블러','투명 blur Acrylic 유리','UseBackdrop'],
    ['General','로그인 시 자동 실행','시작프로그램 트레이 startup','AutoStart'],
    ['Help','도움말','문제 진단 사용법 라이선스','HelpTitle']
  ];
  const pageNames = {Overview:'디스플레이',Brightness:'밝기',Protection:'화면 보호',Layout:'창 배치',Shortcuts:'단축키',General:'일반',Help:'도움말'};
  const searchInput = $('#settingsSearch'), results = $('#searchResults');
  const sidebar = $('#settingsSidebar'), searchButton = $('#openSearch');
  let sidebarHovered = false, sidebarKeyboard = false, leaveTimer;
  function updateSidebar() {
    sidebar.classList.toggle('expanded', sidebarHovered || sidebarKeyboard || sidebar.classList.contains('search-open'));
  }
  sidebar.addEventListener('pointerenter', e => {
    if (e.pointerType === 'touch') return;
    clearTimeout(leaveTimer);
    sidebarHovered = true;
    updateSidebar();
  });
  sidebar.addEventListener('pointerleave', () => {
    clearTimeout(leaveTimer);
    leaveTimer = setTimeout(() => { sidebarHovered = false; updateSidebar(); }, 90);
  });
  sidebar.addEventListener('focusin', e => {
    sidebarKeyboard = e.target.matches(':focus-visible');
    updateSidebar();
  });
  function openSearch() {
    sidebar.classList.add('search-open');
    searchButton.setAttribute('aria-expanded', 'true');
    updateSidebar();
    searchInput.focus({ preventScroll: true });
    searchInput.select();
  }
  function closeSearch(returnFocus = false) {
    if (returnFocus) searchButton.focus({ preventScroll: true });
    sidebar.classList.remove('search-open');
    searchButton.setAttribute('aria-expanded', 'false');
    clearSearch();
    updateSidebar();
  }
  searchButton.addEventListener('click', openSearch);
  searchInput.addEventListener('focus', () => {
    sidebar.classList.add('search-open');
    searchButton.setAttribute('aria-expanded', 'true');
    updateSidebar();
  });
  sidebar.addEventListener('focusout', () => queueMicrotask(() => {
    if (sidebar.contains(document.activeElement)) return;
    sidebarKeyboard = false;
    if (sidebar.classList.contains('search-open')) closeSearch();
    else updateSidebar();
  }));
  document.addEventListener('pointerdown', e => {
    if (sidebar.classList.contains('search-open') && !sidebar.contains(e.target)) {
      if (sidebar.contains(document.activeElement)) document.activeElement.blur();
      closeSearch();
    }
  });
  sidebar.addEventListener('keydown', e => {
    if (e.key === 'Escape' && !e.isComposing && sidebar.classList.contains('search-open')) {
      closeSearch(true);
      sidebarHovered = sidebarKeyboard = false;
      updateSidebar();
      e.preventDefault();
      e.stopPropagation();
    } else if (e.key === 'Escape') {
      sidebarHovered = sidebarKeyboard = false;
      updateSidebar();
    }
  });
  const normalizeSearch = text => text.toLocaleLowerCase().replace(/[\s+·/:-]/g, '');
  function clearSearch() { searchInput.value = ''; updateSearch(); }
  function updateSearch() {
    const query = normalizeSearch(searchInput.value.trim());
    if (query) {
      sidebar.classList.add('search-open');
      searchButton.setAttribute('aria-expanded', 'true');
      updateSidebar();
    }
    results.replaceChildren(); results.hidden = !query; $('#navigation').hidden = !!query; $('#clearSearch').hidden = !searchInput.value;
    if (!query) { safeText($('#searchAnnouncement'), ''); return; }
    const matches = searchIndex.filter(item => normalizeSearch(item.slice(1,3).join(' ') + t(item[1]) + t(pageNames[item[0]])).includes(query));
    safeText($('#searchAnnouncement'), language === 'EN' ? matches.length + ' results' : '검색 결과 ' + matches.length + '개');
    if (!matches.length) { const empty = document.createElement('p'); empty.className = 'search-empty'; empty.textContent = t('검색 결과가 없습니다.'); results.append(empty); }
    matches.forEach(([page, title, keywords, id]) => {
      const button = document.createElement('button'), name = document.createElement('span'), section = document.createElement('small');
      button.className = 'search-result'; name.textContent = t(title); section.textContent = t(pageNames[page]); button.append(name,section);
      button.addEventListener('click', async () => {
        closeSearch(true); await selectPage(page);
        const target = document.getElementById(id); if (!target) return;
        if (!target.matches('input,select,button,[tabindex]')) target.tabIndex = -1;
        target.scrollIntoView({block:'center',behavior:'instant'}); target.focus({preventScroll:true});
        target.classList.remove('search-highlight'); void target.offsetWidth; target.classList.add('search-highlight');
      }); results.append(button);
    });
  }
  searchInput.addEventListener('input', updateSearch);
  $('#clearSearch').addEventListener('click', () => { clearSearch(); searchInput.focus(); });
  searchInput.addEventListener('keydown', e => {
    if (e.key === 'ArrowDown') { $('button',results)?.focus(); e.preventDefault(); }
    if (e.key === 'Enter' && !e.isComposing) { $('button',results)?.click(); e.preventDefault(); }
  });
  results.addEventListener('keydown', e => {
    const buttons = $$('button',results), i = buttons.indexOf(document.activeElement);
    if (e.key === 'ArrowDown') { buttons[Math.min(buttons.length-1,i+1)]?.focus(); e.preventDefault(); }
    if (e.key === 'ArrowUp') { (i > 0 ? buttons[i-1] : searchInput).focus(); e.preventDefault(); }
  });
  document.addEventListener('keydown', async e => {
    if (!editor.open && e.ctrlKey && !e.altKey && e.key.toLowerCase() === 'f') {
      e.preventDefault();
      await openDisplaySettings();
      openSearch();
    }
  });
  $$('[data-page]').forEach(b => b.addEventListener('click', () => { closeSearch(); selectPage(b.dataset.page); }));
  $$('[data-button]').forEach(b => b.addEventListener('click', () => send({ action: 'button', name: b.dataset.button })));
  $$('[data-caption]').forEach(b => b.addEventListener('click', () => send({ action: 'caption', value: b.dataset.caption })));
  // Native WebView2 app-region handles dragging/double-click/system menu without
  // asynchronous JavaScript mouse messages or a background helper window.
  $$('[data-field]').forEach(e => e.addEventListener('change', () => {
    if (e.tagName === 'SELECT') field(e.id, Number(e.value));
    else if (e.type === 'checkbox' || e.type === 'radio') field(e.id, e.checked);
    else field(e.id, e.value);
  }));
  window.addEventListener('error', e => { window.monitorShadeError = e.message; });
  if (host) { host.addEventListener('message', e => { if (e.data.state) applyState(e.data.state); else if (e.data.error) notify(e.data.error); }); send({ action: 'ready' }); }
})();
