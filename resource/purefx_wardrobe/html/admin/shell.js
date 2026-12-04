(() => {
  const ROW = 3.75, AHEAD = 5, HITS = 6;
  const GROUPS = [['home'], ['adm_g_clothes', 'pieces', 'prices', 'sales'], ['adm_g_places', 'stores', 'rooms', 'barbers', 'surgeons', 'tattoos'], ['adm_g_people', 'players', 'jobs', 'uniforms'], ['adm_g_server', 'rules', 'categories', 'log']];
  const defs = {}, order = [];
  let cur = null, openId = null, wanted = null, chosen = new Set(), rows = new Map(), shown = [], detail = null, ui = null, hoverId = null;

  A.screen = (key, def) => { def.key = key; defs[key] = def; };
  A.screens = order;
  A.finders = [];
  A.page = () => cur;
  A.openId = () => openId;
  A.chosen = () => cur.items().filter(x => chosen.has(cur.id(x)));
  A.unchoose = () => { chosen.clear(); A.paint(); };
  const win = () => A.layout !== 'sides';
  const flat = () => cur.flat === 'always' || (!!cur.flat && win());
  const find = id => cur.items().find(x => cur.id(x) === id);

  function nav(box) {
    const n = A.el('nav', 'nvs scroll', '<i class="pill"></i>'), o = {}, kids = {};
    for (const [title, ...keys] of GROUPS.map(g => g.length === 1 ? [null, g[0]] : g)) {
      if (title) n.appendChild(A.txt(A.el('div', 'sec'), A.T(title)));
      for (const key of keys) {
        const d = defs[key], b = A.el('button', 'nv', `${A.use(d.icon)}<span></span>`);
        A.txt(b.lastChild, A.T(d.title));
        b.title = A.T(d.title);
        b.onclick = () => A.go(key);
        n.appendChild(b);
        o[key] = b;
      }
    }
    box.appendChild(n);
    return {
      mark() {
        for (const b of Object.values(kids)) b.hidden = true;
        let on = o[cur.key];
        if (!win() && cur.kids) {
          let after = on;
          for (const [k, label] of cur.kids()) {
            let b = kids[k];
            if (!b) { b = kids[k] = A.el('button', 'nv kid', '<span></span>'); b.onclick = () => cur.pickKid(k); }
            A.txt(b.firstChild, label);
            if (after.nextSibling !== b) after.after(b);
            b.hidden = false;
            after = b;
            if (k === cur.kid()) on = b;
          }
        }
        A.glide(n, on);
      },
    };
  }
  function chips() {
    const c = A.el('div', 'chips', '<i class="pill"></i>');
    c.mark = () => {
      c.hidden = !win() || !cur.kids || chosen.size > 0;
      if (c.hidden) return;
      const list = cur.kids(), sign = cur.key + JSON.stringify(list);
      if (c._sign !== sign) {
        c._sign = sign;
        c.querySelectorAll('button').forEach(b => b.remove());
        for (const [k, label] of list) {
          const b = A.txt(A.el('button'), label);
          b.dataset.v = k;
          b.onclick = () => cur.pickKid(k);
          c.appendChild(b);
        }
      }
      A.glide(c, [...c.children].find(b => b.dataset.v === cur.kid()));
    };
    return c;
  }
  function finder() {
    const box = A.el('div', 'find'), f = A.search(q => look(q)), list = A.el('div', 'hits');
    f.input.placeholder = A.T('adm_find');
    list.hidden = true;
    box.append(f, list);
    box.input = f.input;
    let turn = 0, hits = [], at = 0;
    const mark = () => [...list.querySelectorAll('button')].forEach((b, i) => b.classList.toggle('is-active', i === at));
    const pick = h => { f.input.value = ''; list.hidden = true; f.input.blur(); h.go(); };
    async function look(q) {
      const mine = ++turn;
      if (!q) { list.hidden = true; return; }
      const found = order.filter(s => A.T(s.title).toLowerCase().includes(q)).map(s => ({ icon: s.icon, text: A.T(s.title), go: () => A.go(s.key) }));
      for (const part of await Promise.all(A.finders.map(fn => fn(q)))) found.push(...part.slice(0, HITS));
      if (mine !== turn) return;
      hits = found;
      at = 0;
      list.replaceChildren(...(found.length ? found.map((h, i) => {
        const b = A.el('button', '', A.use(h.icon));
        b.appendChild(A.cell(h.text, h.sub));
        b.onmousedown = e => e.preventDefault();
        b.onclick = () => pick(h);
        b.onmouseenter = () => { at = i; mark(); };
        return b;
      }) : [A.txt(A.el('div', 'note'), A.T('ui_nothing'))]));
      list.hidden = false;
      mark();
    }
    f.input.addEventListener('blur', () => { list.hidden = true; });
    f.input.addEventListener('keydown', e => {
      if (e.key === 'Escape') { f.input.value = ''; list.hidden = true; return; }
      if (list.hidden || !hits.length) return;
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') { e.preventDefault(); at = (at + (e.key === 'ArrowDown' ? 1 : hits.length - 1)) % hits.length; mark(); }
      else if (e.key === 'Enter') pick(hits[at]);
    });
    return box;
  }
  function state() {
    const s = A.el('div', 'state', '<i></i><span></span>');
    A.setState = open => { s.classList.toggle('is-bad', !open); A.txt(s.lastChild, A.T(open ? 'adm_open' : 'adm_closed')); };
    return s;
  }
  const close = () => { const b = A.icon('pf-close', A.T('ui_exit'), A.leave); b.id = 'exit'; return b; };

  A.build = () => {
    A.built = true;
    order.length = 0;
    for (const g of GROUPS) for (const k of g) if (defs[k]) order.push(defs[k]);
    cur = null;
    rows = new Map();
    const left = A.el('aside', 'menu2', '<img class="logo" src="logo.svg" alt="PureFX">'), n = nav(left);
    left.appendChild(state());
    ui = { nav: n, chips: chips(), find: finder(), title: A.el('h1'), acts: A.el('div', 'acts'), tools: A.el('div', 'tools2'), bulk: A.el('div', 'bulk'), heads: A.el('div', 'tr hd'), list: A.el('div', 'scroll rows'), free: A.el('div', 'free scroll'), det: A.el('div', 'det') };
    ui.list.addEventListener('scroll', () => { if (!ui.queued) { ui.queued = true; requestAnimationFrame(() => { ui.queued = false; drawRows(); }); } }, { passive: true });
    const main = A.el('main', 'main2'), top = A.el('div', 'top');
    const table = A.el('div', 'tb');
    table.append(ui.heads, ui.list);
    if (win()) {
      top.append(ui.title, ui.acts, ui.find, close());
      main.append(top, ui.chips, ui.tools, ui.bulk, table, ui.free, ui.det);
      const w = A.el('div', 'card2 lay-window');
      w.append(left, main);
      A.$('stage').replaceChildren(w);
    } else {
      top.append(ui.find);
      main.append(top, ui.tools, ui.bulk, table, ui.free, ui.acts);
      const l = A.el('div', 'card2 lay-left'), r = A.el('div', 'card2 lay-right'), head = A.el('div', 'top');
      head.append(ui.title, close());
      l.append(left, main);
      r.append(head, ui.det);
      A.$('stage').replaceChildren(l, r);
    }
    for (const s of order) if (s.built) s.built();
    A.lookBuilt();
  };

  A.go = (key, id) => {
    const s = defs[key];
    wanted = id ?? null;
    if (cur && cur !== s && cur.hide) cur.hide();
    const fresh = cur !== s;
    cur = s;
    if (fresh) { openId = null; chosen.clear(); clearRows(); dropDetail(); ui.list.scrollTop = 0; }
    ui.acts.replaceChildren(...(s.actions ? s.actions() : []));
    ui.tools.replaceChildren(...(s.tools ? s.tools() : []));
    ui.bulk.replaceChildren(...(s.bulk ? [A.el('b'), ...s.bulk()] : []));
    ui.free.hidden = !s.free;
    ui.list.parentNode.hidden = !!s.free;
    if (s.free) ui.free.replaceChildren(s.free());
    A.paint();
    if (s.load) s.load();
  };
  const SOON = 400;
  let again = 0;
  const reload = () => {
    if (!A.isOpen || !cur || !cur.load) return;
    if (A.busy()) again = setTimeout(reload, SOON);
    else cur.load();
  };
  A.changed = kind => {
    if (A.ownJustNow() || A.busy()) return;
    if (kind === 'setting') A.learn();
    if (!cur || !(cur.kinds || []).includes(kind)) return;
    clearTimeout(again);
    again = setTimeout(reload, SOON);
  };
  A.start = changed => {
    A.setState(!!A.status && A.status.open);
    A.lookAgain();
    A.go(!changed && cur ? cur.key : 'home');
  };
  A.stop = () => { if (cur && cur.hide) cur.hide(); };
  A.fit = () => { const w = innerWidth / A.rem(); document.body.classList.toggle('tight', w < 100); document.body.classList.toggle('tiny', w < 75); drawRows(); A.lookAgain(); };
  A.seek = () => ui.find.input.focus();

  function clearRows() {
    for (const r of rows.values()) r.el.remove();
    rows.clear();
    ui.list.replaceChildren();
  }
  A.forgetRows = clearRows;
  const gridOf = () => `${cur.pick ? '1.25rem ' : ''}minmax(0, 1fr) ${(cur.cols || []).map(c => c.width).join(' ')}`;

  function makeRow(id) {
    const r = { id }, get = () => find(id), x = get(), c = cur.cell(x);
    r.el = A.el('div', win() ? 'tr it' : 'it3');
    r.el.dataset.id = id;
    if (cur.pick) {
      r.tick = A.tick(A.T('adm_pick'), () => { if (chosen.has(id)) chosen.delete(id); else chosen.add(id); A.paint(); });
      r.el.appendChild(r.tick);
    }
    const name = A.el('div', 'cellname');
    r.thumb = A.el('span', 'th');
    if (c.icon) r.thumb.innerHTML = A.use(c.icon, 'glyph');
    r.name = A.cell('');
    name.append(r.thumb, r.name);
    r.el.appendChild(name);
    r.cols = [];
    if (win()) {
      r.el.style.gridTemplateColumns = gridOf();
      for (const col of cur.cols || []) { const e = col.make(get); r.cols.push(e); r.el.appendChild(e); }
    } else if (c.quick !== undefined) { r.quick = A.el('span', 'quick num'); r.el.appendChild(r.quick); }
    r.el.addEventListener('click', e => { if (!flat() && !e.target.closest('.field, .check, .dd, .tick, button')) A.open(openId === id && win() ? null : id); });
    r.el.addEventListener('mouseenter', () => { hoverId = id; show(); });
    r.el.addEventListener('mouseleave', () => { if (hoverId === id) { hoverId = null; show(); } });
    return r;
  }
  function paintRow(r, x) {
    const c = cur.cell(x);
    if (c.cat) A.thumb(r.thumb, c.cat, c.src);
    r.name.set(c.title, c.sub);
    if (r.quick) A.txt(r.quick, c.quick ?? '');
    if (r.tick) r.tick.classList.toggle('is-on', chosen.has(r.id));
    r.el.classList.toggle('is-active', openId === r.id);
    r.el.classList.toggle('is-off', !!c.off);
    r.el.classList.toggle('is-flat', flat());
    for (const e of r.cols) if (e.sync) e.sync(x);
  }
  function drawRows() {
    if (!cur || cur.free || !ui) return;
    const rem = A.rem(), tall = !!cur.tall, box = ui.list;
    let from = 0, to = shown.length;
    if (tall) {
      from = Math.max(0, Math.floor(box.scrollTop / rem / ROW) - AHEAD);
      to = Math.min(shown.length, Math.ceil((box.scrollTop + box.clientHeight) / rem / ROW) + AHEAD);
    }
    const want = new Map();
    for (let i = from; i < to; i++) want.set(cur.id(shown[i]), i);
    for (const [id, r] of rows) if (!want.has(id)) { r.el.remove(); rows.delete(id); }
    let inner = box;
    if (tall) {
      inner = box.querySelector('.vrows');
      if (!inner) { inner = A.el('div', 'vrows'); box.replaceChildren(inner); }
      inner.style.height = shown.length * ROW + 'rem';
    }
    let n = 0;
    for (const [id, i] of want) {
      let r = rows.get(id);
      if (!r) rows.set(id, r = makeRow(id));
      if (tall) { if (!r.el.isConnected) inner.appendChild(r.el); r.el.style.top = i * ROW + 'rem'; }
      else if (inner.children[n] !== r.el) inner.insertBefore(r.el, inner.children[n] || null);
      n++;
      paintRow(r, shown[i]);
    }
    let none = box.querySelector(':scope > .empty');
    if (!shown.length && !none) box.appendChild(none = A.el('div', 'empty'));
    if (none) { A.txt(none, A.T(cur.empty || 'ui_nothing')); none.hidden = shown.length > 0; }
  }

  const stateOf = x => cur.detailState ? cur.detailState(x) : '';
  function dropDetail() { detail = null; ui.det.replaceChildren(); }
  function drawDetail() {
    const x = openId != null && !cur.free ? find(openId) : null;
    if (openId != null && !x && !cur.free) openId = null;
    if (!x || (!cur.detail && win())) dropDetail();
    else if (!detail || detail.id !== openId || detail.key !== cur.key || detail.state !== stateOf(x)) {
      dropDetail();
      const get = () => find(openId) || x, d = cur.detail ? cur.detail(get) : { nodes: [] };
      const body = A.el('div', 'scroll form');
      detail = { id: openId, key: cur.key, state: stateOf(x), parts: [], sync: d.sync };
      if (cur.detailFirst) body.append(...d.nodes);
      if (!win()) for (const col of cur.cols || []) { const e = col.make(get); detail.parts.push(e); const l = A.line(col.label, e); if (col.wide) l.classList.add('wide'); if (!col.label || col.plain) l.classList.add('bare'); body.appendChild(l); }
      if (!cur.detailFirst) body.append(...d.nodes);
      if (win()) {
        const head = A.el('div', 'hdr');
        detail.head = A.cell('');
        head.append(detail.head, A.icon('pf-close', A.T('shop_close'), () => A.open(null)));
        ui.det.append(head);
      }
      ui.det.append(body);
      if (d.foot) { const f = A.el('div', 'foot'); f.append(...d.foot); ui.det.append(f); }
    }
    if (detail) {
      const c = cur.cell(x);
      if (detail.head) detail.head.set(c.title, c.about ?? c.sub);
      for (const e of detail.parts) {
        if (e.sync) e.sync(x);
        e.closest('.line').hidden = e.classList.contains('is-none');
      }
      if (detail.sync) detail.sync(x);
    }
    ui.det.hidden = !detail;
    const many = chosen.size;
    A.txt(ui.title, !win() && many ? A.T('adm_chosen', many) : !win() && detail ? cur.cell(x).title : A.T(cur.title));
    if (!win()) document.querySelector('.lay-right').classList.toggle('is-empty', !detail);
  }

  A.paint = () => {
    if (!cur || !ui) return;
    shown = cur.free ? [] : cur.items();
    for (const id of [...chosen]) if (!find(id)) chosen.delete(id);
    if (wanted != null && shown.some(x => cur.id(x) === wanted)) { openId = wanted; wanted = null; }
    ui.nav.mark();
    ui.chips.mark();
    ui.tools.hidden = chosen.size > 0 || !ui.tools.children.length;
    ui.bulk.hidden = !chosen.size;
    if (chosen.size) A.txt(ui.bulk.firstChild, A.T('adm_chosen', chosen.size));
    ui.heads.hidden = !win() || !!cur.free || !(cur.cols || cur.pick);
    if (!ui.heads.hidden) {
      const sign = cur.key + (cur.headSign ? cur.headSign() : '');
      if (ui.heads._sign !== sign) {
        ui.heads._sign = sign;
        ui.heads.style.gridTemplateColumns = gridOf();
        ui.headTick = cur.pick ? A.tick(A.T('adm_choose_all'), () => { const all = shown.every(x => chosen.has(cur.id(x))); shown.forEach(x => all ? chosen.delete(cur.id(x)) : chosen.add(cur.id(x))); A.paint(); }) : null;
        ui.heads.replaceChildren(...(ui.headTick ? [ui.headTick] : []), A.txt(A.el('span'), A.T(cur.nameHead || 'adm_name')), ...(cur.cols || []).map(c => c.head ? c.head() : A.txt(A.el('span'), c.label)));
      }
      if (ui.headTick) ui.headTick.classList.toggle('is-on', chosen.size > 0);
    }
    if (!win() && openId == null && shown.length && !flat() && !cur.free) openId = cur.id(shown[0]);
    drawRows();
    drawDetail();
    show();
  };
  A.open = id => {
    wanted = null;
    openId = id;
    A.paint();
  };
  A.reveal = id => {
    openId = id;
    const i = cur.items().findIndex(x => cur.id(x) === id);
    if (i >= 0 && cur.tall) ui.list.scrollTop = Math.max(0, (i - 2) * ROW * A.rem());
    A.paint();
  };
  A.closeDetail = () => {
    if (chosen.size) { A.unchoose(); return true; }
    if (openId == null || !win()) return false;
    A.open(null);
    return true;
  };
  A.redoDetail = () => { if (ui) { dropDetail(); A.paint(); } };

  function show() {
    const x = hoverId != null ? find(hoverId) : openId != null ? find(openId) : null;
    A.preview(x && cur.look ? cur.look(x) : null);
  }
})();
