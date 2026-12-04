(() => {
  const MANY = 500, MAX = 10000000;
  const FILTERS = [['all', 'adm_every_piece'], ['hidden', 'adm_hidden_short'], ['off', 'adm_off_sale'], ['job', 'adm_job_pieces'], ['price', 'adm_own_price'], ['changed', 'adm_changed']];
  const P = { g: 'm', cat: null, query: '', filter: 'all', sort: null, list: [], prices: {}, changes: {}, groups: [], def: 100 };
  const cache = new Map(), asked = new Map();
  let tools = null, round = 0, more = null;

  const catDef = () => A.cats.find(c => c.key === P.cat) || {};
  const label = () => A.catLabel(P.cat);
  const priceKey = p => `${P.g}|${p.coll.toLowerCase()}|${catDef().prefix}|${p.li}`;
  const basePrice = p => p.price ?? P.prices[`cat|${P.g}|${P.cat}`] ?? P.def;
  const priceOf = p => P.prices[priceKey(p)] ?? basePrice(p);
  const collName = c => c || A.T('ui_rockstar');
  const named = p => p.label !== label();
  const titleOf = p => named(p) ? p.label : `${collName(p.coll)} ${p.li}`;
  const isChanged = p => !!P.changes[p.key];
  const ref = p => ({ key: p.key });
  const find = key => P.list.find(p => p.key === key);
  const picOf = (p, t) => A.picSrc(P.g, p.coll, catDef().prefix, p.li, t || 0);
  const here = () => A.page() && A.page().key === 'pieces';
  const jobList = () => [['', A.T('adm_no_job')], ...P.groups.map(g => [g, g])];

  let seen = null, seenSign = '';
  function items() {
    const sign = [P.g, P.cat, P.query, P.filter, P.sort].join('|');
    if (seen && seenSign === sign) return seen;
    const q = P.query, n = /^\d+$/.test(q) ? Number(q) : null;
    const own = P.filter === 'price' ? new Set(Object.keys(P.prices).map(k => k.split('|').slice(0, 4).join('|'))) : null;
    const test = { all: () => true, hidden: p => p.hidden, off: p => p.notForSale, job: p => !!p.job, price: p => own.has(priceKey(p)), changed: isChanged }[P.filter] || (p => p.job === P.filter.slice(4));
    const out = P.list.filter(p => test(p) && (!q || (n !== null ? p.li === n : `${p.label} ${collName(p.coll)} ${p.li}`.toLowerCase().includes(q))));
    if (P.sort) out.sort((a, b) => (priceOf(a) - priceOf(b)) * (P.sort === 'up' ? 1 : -1));
    seen = out;
    seenSign = sign;
    return out;
  }
  function changed() { seen = null; if (here()) A.paint(); }
  function again() { seen = null; if (here()) { A.paint(); } }

  function keepList(key, data) {
    const known = new Map((cache.get(key) || []).map(p => [p.key, p]));
    cache.set(key, A.list(data).map(p => Object.assign(known.get(p.key) || {}, { job: undefined, price: undefined, hidden: false, notForSale: false, removed: false }, p)));
  }
  A.pieceList = async (g, cat) => {
    const key = `${g}|${cat}`;
    if (cache.has(key)) return cache.get(key);
    if (!asked.has(key)) asked.set(key, A.post('adminPieces', { g, cat }).then(r => { asked.delete(key); if (r.ok) keepList(key, r.data); return r.ok ? cache.get(key) : null; }));
    return asked.get(key);
  };

  async function load() {
    const key = `${P.g}|${P.cat}`, mine = ++round;
    P.list = cache.get(key) || [];
    changed();
    const [list, prices, changes, settings] = await Promise.all([A.post('adminPieces', { g: P.g, cat: P.cat }), A.call('getPrices'), A.call('getChanges'), A.call('getSettings')]);
    if (mine !== round) return;
    if (list.ok) { keepList(key, list.data); P.list = cache.get(key); } else A.toast(A.why(list.why), true);
    if (prices.ok) P.prices = A.map(prices.data);
    if (changes.ok) P.changes = A.map(changes.data);
    if (settings.ok) {
      const groups = Object.keys(A.map(settings.data.jobGroups)).sort();
      P.def = settings.data.defaultPrice;
      if (JSON.stringify(groups) !== JSON.stringify(P.groups)) { P.groups = groups; if (here()) { A.forgetRows(); A.redoDetail(); redoBulk(); } if (tools) tools.filters(); }
    }
    changed();
  }

  const snap = p => ({ hidden: p.hidden, notForSale: p.notForSale, job: p.job, label: p.label, changed: P.changes[p.key] });
  const FIELDS = { hidden: (p, v) => { p.hidden = v; }, notForSale: (p, v) => { p.notForSale = v; }, job: (p, v) => { p.job = v || undefined; }, label: (p, v) => { p.label = v || label(); } };
  async function setFields(list, changes) {
    if (!list.length) return { ok: true };
    const before = new Map(list.map(p => [p, snap(p)]));
    const after = new Map(list.map(p => {
      const x = { ...before.get(p), changed: { ...(before.get(p).changed || {}), ...changes } };
      for (const [f, v] of Object.entries(changes)) if (FIELDS[f]) FIELDS[f](x, v);
      return [p, x];
    }));
    return A.change({
      key: `piece ${list.length === 1 ? list[0].key : 'many'} ${Object.keys(changes)}`, from: before, to: after,
      show: m => {
        for (const [p, x] of m) {
          p.hidden = x.hidden; p.notForSale = x.notForSale; p.job = x.job; p.label = x.label;
          if (x.changed) P.changes[p.key] = x.changed; else delete P.changes[p.key];
        }
        again();
      },
      call: async () => {
        if (list.length === 1) return A.call('setPiece', ref(list[0]), changes);
        for (let i = 0; i < list.length; i += MANY) {
          const r = await A.call('setPieces', list.slice(i, i + MANY).map(ref), changes);
          if (!r.ok) { if (i) load(); return r; }
        }
        return { ok: true };
      },
    });
  }
  async function setPrice(keys, price) {
    if (!keys.length) return { ok: true };
    return A.change({
      key: 'price ' + (keys.length === 1 ? keys[0] : 'many'), from: keys.map(k => P.prices[k]), to: keys.map(() => price),
      show: list => { keys.forEach((k, i) => { if (list[i] == null) delete P.prices[k]; else P.prices[k] = list[i]; }); again(); },
      call: () => A.call('setPrices', keys, price),
    });
  }
  async function reset(list) {
    for (let i = 0; i < list.length; i += MANY) {
      const part = list.slice(i, i + MANY).map(ref), r = part.length === 1 ? await A.call('resetPiece', part[0]) : await A.call('resetPieces', part);
      if (!r.ok) { A.toast(A.why(r.why), true); break; }
    }
    more = null;
    await load();
    if (here()) A.redoDetail();
  }

  const COLS = () => [
    {
      label: A.T('adm_price'), width: '7rem',
      head() {
        const b = A.el('button', 'sort', `<span></span>${A.use('pf-down')}`);
        A.txt(b.firstChild, A.T('adm_price'));
        b.onclick = () => { P.sort = P.sort === null ? 'up' : P.sort === 'up' ? 'down' : null; b.className = 'sort' + (P.sort ? ' is-on ' + P.sort : ''); changed(); };
        return b;
      },
      make(get) { const f = A.input({ kind: 'int', min: 0, max: MAX, onSave: v => setPrice([priceKey(get())], v) }); f.sync = p => { f.set(P.prices[priceKey(p)]); f.hint(A.money(basePrice(p))); }; return f; },
    },
    { label: A.T('adm_for_sale'), width: '4.75rem', make(get) { const c = A.check('', true, v => setFields([get()], { notForSale: !v })); c.sync = p => c.set(!p.notForSale); return c; } },
    { label: A.T('adm_visible'), width: '4.75rem', make(get) { const c = A.check('', true, v => setFields([get()], { hidden: !v })); c.sync = p => { c.set(!p.hidden); c.firstChild.disabled = !!p.removed; }; return c; } },
    { label: A.T('adm_job'), width: '9rem', make(get) { const d = A.dropdown(jobList(), '', v => setFields([get()], { job: v || false })); d.sync = p => d.set(p.job || ''); return d; } },
  ];

  function detail(get) {
    const p = get(), nodes = [], lines = [];
    if (p.removed) nodes.push(A.txt(A.el('div', 'note'), A.T('adm_removed_note')));
    const name = A.input({ kind: 'text', max: 60, placeholder: label(), onSave: v => setFields([get()], { label: v ?? false }) });
    const about = A.input({ kind: 'text', max: 200, placeholder: A.T('adm_normal'), onSave: v => setFields([get()], { description: v ?? false }) });
    const weight = A.input({ kind: 'int', min: 0, max: 50000, placeholder: A.T('adm_normal'), onSave: v => setFields([get()], { weight: v ?? false }) });
    nodes.push(A.line(A.T('adm_name'), name), A.line(A.T('adm_description'), about), A.line(A.T('adm_weight'), weight));
    const colourOf = t => (more && more.key === p.key && A.map(more.colours)[t]) || {};
    if (p.colours > 1) {
      const heads = A.el('div', 'crow heads', '<b></b><i></i><i></i>');
      ['adm_colours', 'adm_price', 'adm_visible'].forEach((k, i) => A.txt(heads.children[i], A.T(k)));
      nodes.push(heads);
      for (let t = 0; t < p.colours; t++) {
        const row = A.el('div', 'crow', '<span class="th"></span><b></b>'), k = `${priceKey(p)}|${t}`;
        A.thumb(row.firstChild, P.cat, picOf(p, t) || picOf(p));
        A.txt(row.children[1], `${A.T('ui_colour')} ${t + 1}`);
        const pr = A.input({ kind: 'int', min: 0, max: MAX, onSave: v => setPrice([k], v) }), on = A.check('', true, v => setColour(t, !v));
        row.append(pr, on);
        row.onmouseenter = () => A.preview({ key: p.key, tex: t });
        row.onmouseleave = () => A.preview({ key: p.key, tex: 0 });
        lines.push({ pr, on, k, t });
        nodes.push(row);
      }
    }
    function setColour(t, v) {
      A.change({
        key: `colour ${p.key} ${t}`, from: !!colourOf(t).hidden, to: v,
        show: x => { if (more && more.key === p.key) more.colours = { ...A.map(more.colours), [t]: { ...colourOf(t), hidden: x } }; lines[t].on.set(!x); },
        call: () => A.call('setPiece', ref(p), { colours: { [t]: { hidden: v } } }),
      }).then(r => { if (r.ok) { P.changes[p.key] = { ...(P.changes[p.key] || {}) }; again(); } });
    }
    const back = A.btn(A.T('adm_back_app'), '', () => reset([get()]));
    if (!more || more.key !== p.key) A.call('getPiece', ref(p)).then(r => { if (r.ok && r.data) { more = { ...r.data, key: p.key }; if (here()) A.paint(); } });
    return {
      nodes, foot: [back],
      sync(x) {
        const ch = P.changes[x.key] || {};
        name.set(named(x) ? x.label : null);
        about.set(ch.description || null);
        weight.set(ch.weight || ch.weight === 0 ? ch.weight : null);
        back.disabled = !isChanged(x);
        for (const l of lines) { l.pr.set(P.prices[l.k]); l.pr.hint(A.money(P.prices[priceKey(x)] ?? colourOf(l.t).price ?? priceOf(x))); l.on.set(!colourOf(l.t).hidden); }
      },
    };
  }

  function bulk() {
    const list = () => A.chosen(), price = A.input({ kind: 'int', min: 0, max: MAX, placeholder: A.T('adm_price') });
    price.classList.add('num2');
    const put = () => { const r = price.value(); price.classList.toggle('is-bad', !r.ok || r.v == null); if (r.ok && r.v != null) setPrice(list().map(priceKey), r.v); };
    price.input.addEventListener('keydown', e => { if (e.key === 'Enter') put(); });
    const job = A.dropdown([['*', A.T('adm_job')], ...jobList()], '*', v => { job.set('*'); if (v !== '*') setFields(list(), { job: v || false }); });
    const act = (t, f) => A.btn(A.T(t), 'btn-sm', f);
    return [price, act('adm_set_price', put), act('adm_no_price', () => setPrice(list().map(priceKey), null)), act('adm_put_back', () => setFields(list(), { notForSale: false })), act('adm_take_out', () => setFields(list(), { notForSale: true })),
      act('adm_show', () => setFields(list(), { hidden: false })), act('adm_hide', () => setFields(list(), { hidden: true })), job, act('adm_back_app', () => reset(list())), act('adm_clear', A.unchoose)];
  }
  function redoBulk() {
    const box = document.querySelector('.bulk');
    if (box) box.replaceChildren(A.el('b'), ...bulk());
  }

  function makeTools() {
    const g = A.seg([['m', A.T('adm_male')], ['f', A.T('adm_female')]], P.g, v => { P.g = v; fresh(); });
    const f = A.search(q => { P.query = q; changed(); }), box = A.el('div', 'slot');
    f.input.placeholder = A.T('adm_in_list');
    f.input.value = P.query;
    const filters = () => {
      const list = FILTERS.map(([v, k]) => [v, A.T(k)]), at = P.filter.startsWith('job:') ? P.filter.slice(4) : null;
      for (const j of P.groups) list.push(['job:' + j, A.T('adm_job_of', j)]);
      if (at && !P.groups.includes(at)) list.push([P.filter, A.T('adm_job_of', at)]);
      box.replaceChildren(A.dropdown(list, P.filter, v => { P.filter = v; changed(); }));
    };
    filters();
    return { nodes: [g, box, f], filters, g, f };
  }
  function fresh() {
    A.forgetRows();
    A.unchoose();
    A.open(null);
    load();
  }
  function goTo(g, cat, key) {
    P.g = g;
    P.cat = cat;
    P.filter = 'all';
    P.query = '';
    tools = null;
    if (here()) { A.forgetRows(); A.unchoose(); }
    A.go('pieces');
    A.pieceList(g, cat).then(() => { P.list = cache.get(`${g}|${cat}`) || []; seen = null; A.reveal(key); });
  }
  A.pieceFilter = filter => { P.filter = filter; tools = null; seen = null; A.go('pieces'); };

  A.finders.push(async q => {
    const out = A.cats.filter(c => c.label.toLowerCase().includes(q)).map(c => ({ icon: 'pf-' + c.key, text: c.label, sub: A.T('adm_pieces'), go: () => { P.cat = c.key; if (here()) fresh(); else A.go('pieces'); } }));
    if (q.length < 2) return out;
    const lists = await Promise.all(A.cats.map(c => A.pieceList(P.g, c.key)));
    lists.forEach((list, i) => {
      const c = A.cats[i];
      for (const p of list || []) {
        if (out.length > 12) return;
        const t = p.label === c.label ? `${collName(p.coll)} ${p.li}` : p.label;
        if (t.toLowerCase().includes(q)) out.push({ icon: 'pf-' + c.key, text: t, sub: `${c.label} · ${A.T(p.key[0] === 'f' ? 'adm_female' : 'adm_male')}`, go: () => goTo(p.key[0], c.key, p.key) });
      }
    });
    return out;
  });

  A.screen('pieces', {
    icon: 'pf-tops', title: 'adm_pieces', kinds: ['piece', 'price', 'setting'], pick: true, tall: true,
    built() { P.g = A.g; cache.clear(); tools = null; seen = null; this.cols = COLS(); },
    items, id: p => p.key,
    cell: p => ({ title: titleOf(p), sub: p.removed ? A.T('adm_gone') : named(p) ? `${collName(p.coll)} ${p.li}` : '', about: [label(), A.T(P.g === 'f' ? 'adm_female' : 'adm_male'), named(p) && `${collName(p.coll)} ${p.li}`].filter(Boolean).join(' · '), cat: P.cat, src: picOf(p), off: p.hidden || p.removed, quick: A.money(priceOf(p)) }),
    kids: () => A.cats.map(c => [c.key, c.label]),
    kid: () => P.cat,
    pickKid(k) { if (P.cat !== k) { P.cat = k; fresh(); } else A.go('pieces'); },
    tools() { tools = tools || makeTools(); return tools.nodes; },
    bulk, detail,
    look: p => ({ key: p.key, tex: 0 }),
    load() {
      if (!A.cats.some(c => c.key === P.cat)) P.cat = A.cats[0] && A.cats[0].key;
      if (P.cat) load();
    },
  });
})();
