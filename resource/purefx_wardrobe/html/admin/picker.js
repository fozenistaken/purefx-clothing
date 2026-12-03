(() => {
  const COLS = 6, GAP = 0.4375, AHEAD = 1.5;
  let job = null, cat = null, list = [], shown = [], query = '', chosen = null, tex = 0, box, body, foot;
  const tiles = new Map();
  const modal = () => A.$('pick');
  const def = () => A.cats.find(c => c.key === cat) || {};
  const collName = c => c || A.T('ui_rockstar');
  const titleOf = p => p.label === def().label ? `${collName(p.coll)} ${p.li}` : p.label;

  function draw() {
    const r = A.rem(), w = body.clientWidth / r;
    if (!w) return;
    const side = (w - GAP * (COLS - 1)) / COLS, step = side + GAP;
    body.style.height = Math.max(0, Math.ceil(shown.length / COLS) * step - GAP) + 'rem';
    const from = Math.max(0, Math.floor((box.scrollTop / r - step * AHEAD) / step)) * COLS;
    const to = Math.min(shown.length, Math.ceil(((box.scrollTop + box.clientHeight) / r + step * AHEAD) / step) * COLS);
    const want = new Set();
    for (let i = from; i < to; i++) {
      const p = shown[i];
      want.add(p.key);
      let t = tiles.get(p.key);
      if (!t) {
        t = A.el('button', 'tile', '<span class="n num"></span>');
        t.dataset.key = p.key;
        t.title = titleOf(p);
        A.thumb(t, cat, A.picSrc(job.g, p.coll, def().prefix, p.li, 0));
        A.txt(t.lastChild, p.li);
        t.onclick = () => { chosen = p; tex = 0; draw(); tones(); };
        tiles.set(p.key, t);
        body.appendChild(t);
      }
      const at = `translate3d(${(i % COLS) * step}rem, ${Math.floor(i / COLS) * step}rem, 0)`;
      t.style.width = t.style.height = side + 'rem';
      t.style.setProperty('--at', at);
      t.style.transform = at;
      t.classList.toggle('is-active', !!chosen && chosen.key === p.key);
    }
    for (const [k, t] of tiles) if (!want.has(k)) { t.remove(); tiles.delete(k); }
  }
  function tones() {
    const out = [], p = chosen;
    if (p) {
      const row = A.el('div', 'tones');
      for (let t = 0; t < Math.max(1, p.colours || 1); t++) {
        const b = A.el('button', 'tile' + (t === tex ? ' is-active' : ''), '<span class="n num"></span>');
        A.thumb(b, cat, A.picSrc(job.g, p.coll, def().prefix, p.li, t) || A.picSrc(job.g, p.coll, def().prefix, p.li, 0));
        A.txt(b.lastChild, t + 1);
        b.onclick = () => { tex = t; tones(); };
        row.appendChild(b);
      }
      out.push(row);
    }
    const bar = A.el('div', 'bar'), go = A.btn(job.yes, 'btn-primary', () => {
      const v = { key: p.key, coll: p.coll, li: p.li, tex, label: p.label, cat };
      if (job.stay) job.stay(v); else A.endPick(v);
    });
    go.disabled = !p;
    bar.append(A.txt(A.el('div', 'note'), p ? `${titleOf(p)} · ${A.T('adm_colour', tex + 1)}` : A.T('ui_pick_piece')), ...(job.extra ? [job.extra] : []), A.btn(A.T(job.stay ? 'shop_close' : 'ui_cancel'), '', () => A.endPick(null)), go);
    out.push(bar);
    foot.replaceChildren(...out);
  }
  function filter() {
    const q = query, n = /^\d+$/.test(q) ? Number(q) : null;
    shown = list.filter(p => !p.hidden && !p.removed && (!q || (n !== null ? p.li === n : `${p.label} ${collName(p.coll)} ${p.li}`.toLowerCase().includes(q))));
    box.scrollTop = 0;
    let none = box.querySelector('.empty');
    if (!none) box.prepend(none = A.txt(A.el('div', 'empty'), A.T('ui_nothing')));
    none.hidden = shown.length > 0;
    draw();
  }
  async function load() {
    const mine = cat;
    for (const t of tiles.values()) t.remove();
    tiles.clear();
    chosen = null;
    list = [];
    tones();
    filter();
    const r = await A.pieceList(job.g, cat);
    if (!job || cat !== mine) return;
    if (!r) A.toast(A.T('adm_why_failed'), true);
    list = r || [];
    filter();
  }

  A.endPick = v => {
    if (!job) return;
    const { answer } = job;
    job = null;
    A.modal(modal(), false);
    answer(v);
  };
  A.pickPiece = o => new Promise(answer => {
    A.endPick(undefined);
    job = { ...o, answer };
    query = '';
    if (!A.cats.some(c => c.key === cat)) cat = A.cats[0] && A.cats[0].key;
    const top = A.el('div', 'bar'), find = A.search(q => { query = q; filter(); });
    find.input.placeholder = A.T('adm_in_list');
    find.classList.add('grow');
    top.append(A.dropdown(A.cats.map(c => [c.key, c.label]), cat, v => { cat = v; load(); }), find);
    box = A.el('div', 'scroll');
    body = A.el('div', 'pgrid');
    foot = A.el('div', 'cbody');
    box.appendChild(body);
    box.addEventListener('scroll', draw, { passive: true });
    A.$('pickBox').replaceChildren(A.txt(A.el('div', 'dialog-h'), o.title), top, box, foot);
    A.modal(modal(), true);
    requestAnimationFrame(() => job && load());
  });
  addEventListener('resize', () => { if (job) draw(); });
})();
