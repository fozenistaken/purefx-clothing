const A = (() => {
  const RES = typeof parent.GetParentResourceName === 'function' ? parent.GetParentResourceName() : 'purefx_wardrobe';
  const SLOW = 300;
  const $ = id => document.getElementById(id);
  const A = { $, g: 'm', lang: 'en', status: null, cats: [], slots: [], isOpen: false };
  let texts = {}, asking = null;

  A.post = (name, data) => fetch(`https://${RES}/${name}`, { method: 'POST', headers: { 'Content-Type': 'application/json; charset=UTF-8' }, body: JSON.stringify(data || {}) })
    .then(r => r.json()).catch(() => ({ ok: false, why: 'failed' }));
  A.call = (name, ...args) => {
    const list = {};
    args.forEach((v, i) => { if (v != null) list[i + 1] = v; });
    return A.post('adminCall', { call: name, args: list, n: args.length });
  };
  A.list = v => Array.isArray(v) ? v : [];
  A.map = v => v && typeof v === 'object' && !Array.isArray(v) ? v : {};
  A.T = (key, ...args) => { let i = 0; return String(texts[key] ?? key).replace(/%s/g, () => String(args[i++] ?? '')); };
  A.has = key => texts[key] != null;
  A.why = why => A.has('adm_why_' + why) ? A.T('adm_why_' + why) : A.T('adm_why_failed');
  A.money = n => '$' + Number(n).toLocaleString(A.lang);
  A.when = at => new Date(Number(at) * 1000).toLocaleString(A.lang, { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' });
  A.use = (id, cls) => `<svg${cls ? ` class="${cls}"` : ''}><use href="#${id}"/></svg>`;
  A.el = (tag, cls, html) => { const e = document.createElement(tag); if (cls) e.className = cls; if (html != null) e.innerHTML = html; return e; };
  A.txt = (e, t) => { if (e.textContent !== String(t)) e.textContent = t; return e; };
  A.btn = (text, cls, fn) => { const b = A.txt(A.el('button', 'btn' + (cls ? ' ' + cls : '')), text); b.onclick = fn; return b; };

  A.toast = (text, bad) => {
    A.txt($('toastText'), text);
    const t = $('toast');
    t.classList.toggle('is-bad', !!bad);
    t.classList.add('is-on');
    clearTimeout(A.toast.h);
    A.toast.h = setTimeout(() => t.classList.remove('is-on'), 2600);
  };

  const pending = new Map(), QUIET = 1500;
  let lastOwn = 0;
  A.busy = () => pending.size > 0;
  A.ownJustNow = () => Date.now() - lastOwn < QUIET;
  A.change = async ({ key, from, to, show, call }) => {
    let p = pending.get(key);
    if (!p) pending.set(key, p = { good: from, n: 0 });
    const mine = ++p.n;
    show(to);
    const r = await call();
    lastOwn = Date.now();
    if (r.ok) p.good = to; else A.toast(A.why(r.why), true);
    if (mine === p.n) {
      pending.delete(key);
      if (!r.ok) show(p.good);
    }
    return r;
  };

  A.load = async (box, promise) => {
    const note = A.txt(A.el('div', 'note'), A.T('ui_wait'));
    const t = setTimeout(() => box.prepend(note), SLOW);
    const r = await promise;
    clearTimeout(t);
    note.remove();
    if (!r.ok) A.toast(A.why(r.why), true);
    return r;
  };

  A.rem = () => parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
  A.glide = (box, on, jump) => {
    const pill = box.querySelector(':scope > .pill');
    box.querySelectorAll(':scope > button').forEach(b => b.classList.toggle('is-active', b === on));
    if (!on || on.hidden) { pill.style.opacity = '0'; return; }
    const r = A.rem();
    pill.classList.toggle('no-anim', !!jump || pill.style.opacity !== '1');
    pill.style.width = on.offsetWidth / r + 'rem';
    pill.style.height = on.offsetHeight / r + 'rem';
    pill.style.transform = `translate3d(${on.offsetLeft / r}rem, ${on.offsetTop / r}rem, 0)`;
    pill.style.opacity = '1';
    void pill.offsetWidth;
    pill.classList.remove('no-anim');
  };

  A.seg = (list, value, onPick) => {
    const box = A.el('div', 'seg', '<i class="pill"></i>');
    for (const [v, text] of list) {
      const b = A.txt(A.el('button'), text);
      b.dataset.v = v;
      b.onclick = () => { box.set(v); onPick(v); };
      box.appendChild(b);
    }
    box.set = (v, jump) => A.glide(box, [...box.children].find(b => b.dataset.v === String(v)), jump);
    requestAnimationFrame(() => box.set(value, true));
    return box;
  };

  const shutLists = except => document.querySelectorAll('.dd.is-open').forEach(d => { if (d !== except) d.classList.remove('is-open'); });
  document.addEventListener('mousedown', e => shutLists(e.target.closest && e.target.closest('.dd')));
  document.addEventListener('scroll', e => { if (!e.target.closest || !e.target.closest('.dd')) shutLists(); }, true);
  addEventListener('resize', () => shutLists());
  A.dropdown = (list, value, onPick) => {
    const box = A.el('div', 'dd', `<button><span></span>${A.use('pf-down')}</button><div></div>`);
    const [head, menu] = box.children;
    box.set = v => {
      const found = list.find(x => x[0] === v);
      A.txt(head.firstChild, found ? found[1] : '');
      [...menu.children].forEach((b, i) => b.classList.toggle('is-active', list[i][0] === v));
    };
    for (const [v, text] of list) {
      const b = A.txt(A.el('button'), text);
      b.onclick = () => { box.classList.remove('is-open'); box.set(v); onPick(v); };
      menu.appendChild(b);
    }
    head.onclick = () => {
      shutLists(box);
      if (box.classList.contains('is-open')) { box.classList.remove('is-open'); return; }
      const r = A.rem(), h = head.getBoundingClientRect(), edge = r, room = innerHeight - h.bottom - edge, up = room < menu.offsetHeight && h.top > room;
      menu.style.minWidth = h.width / r + 'rem';
      menu.style.maxHeight = Math.min(20, Math.max(6, (up ? h.top - edge : room) / r - 0.375)) + 'rem';
      menu.style.left = Math.max(edge, Math.min(h.left, innerWidth - menu.offsetWidth - edge)) / r + 'rem';
      menu.style.top = (up ? h.top - menu.offsetHeight - 0.375 * r : h.bottom + 0.375 * r) / r + 'rem';
      box.classList.add('is-open');
    };
    box.set(value);
    return box;
  };

  A.search = onType => {
    const f = A.el('label', 'field', `${A.use('pf-search')}<input spellcheck="false" autocomplete="off" maxlength="60">`);
    f.input = f.querySelector('input');
    f.input.placeholder = A.T('inv_search');
    f.input.oninput = () => onType(f.input.value.trim().toLowerCase());
    return f;
  };

  A.input = ({ value, placeholder, kind, min, max, onSave }) => {
    const f = A.el('label', 'field', '<input spellcheck="false" autocomplete="off">'), i = f.firstChild;
    f.input = i;
    const int = kind === 'int';
    if (int) { i.className = 'num'; i.inputMode = 'numeric'; }
    if (!int && max) i.maxLength = max;
    let good = '';
    f.set = (v, now) => {
      if (!now && f.classList.contains('is-bad') && document.activeElement === i) return;
      good = v == null ? '' : String(v);
      if (now || document.activeElement !== i) i.value = good;
      f.classList.remove('is-bad');
    };
    f.hint = v => { i.placeholder = v ?? ''; };
    f.value = () => {
      const t = i.value.trim();
      if (t === '') return { ok: true, v: null };
      if (!int) return { ok: t.length >= (min || 1) && t.length <= (max || 60), v: t };
      const n = /^\d{1,9}$/.test(t) ? Number(t) : NaN;
      return { ok: n >= min && n <= max, v: n };
    };
    i.oninput = () => f.classList.remove('is-bad');
    i.onchange = () => {
      const r = f.value();
      f.classList.toggle('is-bad', !r.ok);
      if (!r.ok || !onSave || i.value.trim() === good) return;
      good = i.value = i.value.trim();
      onSave(r.v);
    };
    i.onkeydown = e => {
      if (e.key === 'Enter') i.blur();
      else if (e.key === 'Escape') { i.value = good; f.classList.remove('is-bad'); }
    };
    i.onfocus = () => i.select();
    f.set(value);
    f.hint(placeholder);
    return f;
  };
  A.keep = (box, list) => {
    const old = box._kept || new Map(), now = new Map();
    list.forEach(([k, make], i) => {
      const e = old.get(k) || make();
      now.set(k, e);
      if (box.children[i] !== e) box.insertBefore(e, box.children[i] || null);
    });
    while (box.children.length > list.length) box.lastChild.remove();
    box._kept = now;
  };
  A.note = (cls, text) => [cls + text, () => A.txt(A.el('div', cls), text)];
  A.check = (text, value, onChange) => {
    const c = A.el('label', 'check', '<input type="checkbox"><i></i><span></span>'), i = c.firstChild;
    A.txt(c.lastChild, text);
    c.set = v => { i.checked = !!v; };
    i.onchange = () => onChange(i.checked);
    c.set(value);
    return c;
  };
  A.line = (text, ...nodes) => {
    const r = A.el('div', 'line', '<b></b>');
    A.txt(r.firstChild, text);
    r.append(...nodes);
    return r;
  };
  let pics = null, usePics = false;
  A.loadPics = async on => {
    usePics = on;
    if (!on || pics) return;
    try { pics = new Map((await fetch('../pics/index.json').then(r => r.json())).map(f => [f.toLowerCase(), f])); } catch { pics = new Map(); }
  };
  A.picSrc = (g, coll, prefix, li, tex) => {
    if (!usePics || !pics) return null;
    const at = t => pics.get(`${g}/${coll || 'base'}/${prefix}_${String(li).padStart(3, '0')}_${String.fromCharCode(97 + t)}.webp`.toLowerCase());
    const found = at(tex || 0);
    return found ? '../pics/' + found : null;
  };
  A.thumb = (box, catKey, src) => {
    if (box._src === src && box._cat === catKey) return;
    box._src = src;
    box._cat = catKey;
    box.classList.remove('has-pic');
    box.querySelectorAll('img, .glyph').forEach(x => x.remove());
    box.insertAdjacentHTML('afterbegin', A.use('pf-' + catKey, 'glyph'));
    if (!src) return;
    const img = new Image();
    img.decoding = 'async';
    img.alt = '';
    img.onload = () => { img.classList.add('ok'); box.classList.add('has-pic'); };
    img.onerror = () => img.remove();
    img.src = src;
    box.prepend(img);
  };

  const MARK = { sprite: 73, colour: 47, scale: 0.7 };
  const PARTS = [['sprite', 1, 1000, 'adm_mark_icon', v => v, v => v], ['colour', 0, 85, 'ui_colour', v => v, v => v], ['scale', 30, 200, 'adm_mark_size', v => Math.round(v * 100), v => v / 100]];
  A.mark = v => v && typeof v === 'object' ? { sprite: v.sprite, colour: v.colour, scale: v.scale } : null;
  A.sameMark = (a, b) => !!a && !!b && PARTS.every(([k]) => a[k] === b[k]);
  A.normalMark = v => A.mark(v) || MARK;
  A.markFields = (own, normal, save) => PARTS.map(([k, min, max, text, show, read]) => {
    const f = A.input({ kind: 'int', min, max, onSave: v => save({ ...(own() || normal()), [k]: v == null ? normal()[k] : read(v) }) });
    f.classList.add('num2');
    f.sync = () => { const o = own(); f.set(o ? show(o[k]) : null); f.hint(show(normal()[k])); };
    return [A.T(text), f];
  });
  A.icon = (id, title, fn, cls) => {
    const b = A.el('button', 'icon-btn' + (cls ? ' ' + cls : ''), A.use(id));
    b.title = title;
    b.onclick = e => { e.stopPropagation(); fn(); };
    return b;
  };
  A.cell = (text, sub) => {
    const c = A.el('span', 'nm', '<b></b><span></span>');
    c.set = (t, s) => { A.txt(c.firstChild, t); A.txt(c.lastChild, s || ''); c.lastChild.hidden = !s; };
    c.set(text, sub);
    return c;
  };
  A.tick = (title, fn) => {
    const t = A.el('button', 'tick', A.use('pf-check'));
    t.title = title;
    t.onclick = e => { e.stopPropagation(); fn(); };
    return t;
  };
  A.modal = (m, on) => {
    clearTimeout(m._hide);
    if (on) { m.hidden = false; requestAnimationFrame(() => requestAnimationFrame(() => m.classList.add('is-open'))); }
    else { m.classList.remove('is-open'); m._hide = setTimeout(() => { m.hidden = true; }, 220); }
  };
  A.ask = (title, text, yes, body) => new Promise(done => {
    if (asking) asking(false);
    const m = $('ask');
    A.txt($('askTitle'), title);
    A.txt($('askText'), text || '');
    $('askText').hidden = !text;
    $('askBody').replaceChildren(...(body ? [body] : []));
    A.txt($('askYes'), yes);
    A.txt($('askNo'), A.T('ui_cancel'));
    A.modal(m, true);
    asking = v => {
      if (v && body && body.valid && !body.valid()) return;
      asking = null;
      A.modal(m, false);
      done(v);
    };
    $('askYes').onclick = () => asking && asking(true);
    $('askNo').onclick = () => asking && asking(false);
    const i = body && body.querySelector('input');
    if (i) { i.focus(); i.addEventListener('keydown', e => { if (e.key === 'Enter' && asking) asking(true); }); }
  });
  A.stopAsking = () => { const on = !!asking; if (on) asking(false); return on; };
  A.shutLists = () => { const on = !!document.querySelector('.dd.is-open'); shutLists(); return on; };

  A.partOf = c => c.prop != null ? 'p' + c.prop : String(c.comp);
  A.catLabel = key => { const c = A.cats.find(x => x.key === key); return c ? c.label : key; };
  A.pieceName = ref => {
    if (!ref || typeof ref !== 'object') return String(ref ?? '');
    const side = g => A.T(g === 'f' ? 'adm_female' : 'adm_male');
    if (ref.category) return `${A.catLabel(ref.category)} · ${side(ref.g)}`;
    let { g, cat, coll, li } = ref;
    if (typeof ref.key === 'string') {
      const p = ref.key.split(':');
      g = p[0]; coll = p[1] === 'base' ? '' : p[1]; li = p[3];
      const c = A.cats.find(x => A.partOf(x) === p[2] && !x.gear && !x.gloves) || A.cats.find(x => A.partOf(x) === p[2]);
      cat = c && c.key;
    }
    const at = `${A.catLabel(cat)} · ${side(g)} · ${coll || A.T('ui_rockstar')} ${li}`;
    return ref.tex == null ? at : `${at} · ${A.T('adm_colour', Number(ref.tex) + 1)}`;
  };


  A.learn = async () => {
    const [cats, slots] = await Promise.all([A.call('getCategories'), A.call('getSlots')]);
    if (cats.ok) A.cats = A.list(cats.data);
    if (slots.ok) A.slots = A.list(slots.data);
  };
  A.leave = () => A.post('adminClose');

  async function open(d) {
    const changed = A.lang !== d.lang || A.layout !== d.layout || !A.built;
    texts = d.texts || {};
    A.lang = d.lang || 'en';
    A.g = d.g;
    A.layout = d.layout;
    A.status = d.status;
    document.documentElement.lang = A.lang;
    document.body.dataset.layout = d.layout;
    if (changed) A.build();
    $('wd').classList.add('is-open');
    A.isOpen = true;
    A.fit();
    await A.loadPics(!!d.pictures);
    if (changed || !A.cats.length) await A.learn();
    if (A.isOpen) A.start(changed);
  }
  function close() {
    A.isOpen = false;
    A.stopAsking();
    A.shutLists();
    A.endPick(undefined);
    A.stop();
    $('wd').classList.remove('is-open');
  }
  document.addEventListener('keydown', e => {
    if (!A.isOpen) return;
    if (e.ctrlKey && e.key.toLowerCase() === 'f') { e.preventDefault(); A.seek(); return; }
    if (e.key !== 'Escape') return;
    if (A.stopAsking() || A.shutLists()) return;
    if (e.target.tagName === 'INPUT') e.target.blur();
    else if (!$('pick').hidden) A.endPick(null);
    else if (!A.closeDetail()) A.leave();
  });
  addEventListener('resize', () => { if (A.isOpen) A.fit(); });
  window.addEventListener('message', e => {
    const d = e.data || {};
    if (e.source !== parent) return;
    if (d.pfxAdmin === 'open') open(d.data); else if (d.pfxAdmin === 'close') close();
    else if (d.pfxAdmin === 'changed' && A.isOpen) A.changed(d.kind);
  });
  A.ready = () => parent.postMessage({ pfxAdminReady: 1 }, '*');
  return A;
})();
