(() => {
  const MAX = 10000000;
  let prices = {}, base = 100, round = 0;
  const here = k => A.page() && A.page().key === k;
  const nameOf = k => k === 'all' ? A.T('adm_every_category') : A.catLabel(k);

  const field = (g, get) => {
    const key = c => `cat|${g}|${c.key}`;
    const f = A.input({
      kind: 'int', min: 0, max: MAX,
      onSave: v => {
        const c = get();
        if (!c.def) {
          A.change({ key: 'cat ' + key(c), from: prices[key(c)], to: v, show: x => { if (x == null) delete prices[key(c)]; else prices[key(c)] = x; A.paint(); }, call: () => A.call('setPrices', [key(c)], v) });
        } else if (v == null) f.set(base, true);
        else A.change({ key: 'default', from: base, to: v, show: x => { base = x; A.paint(); }, call: () => A.call('setSetting', 'defaultPrice', v) });
      },
    });
    f.sync = c => {
      f.classList.toggle('is-none', !!c.def && g === 'f');
      f.set(c.def ? base : prices[key(c)]);
      f.hint(A.money(base));
    };
    return f;
  };
  A.screen('prices', {
    icon: 'pf-tag', title: 'adm_cat_prices', kinds: ['price', 'setting'], nameHead: 'ui_category', detail: null,
    built() { this.cols = [{ label: A.T('adm_male'), width: '8rem', make: get => field('m', get) }, { label: A.T('adm_female'), width: '8rem', make: get => field('f', get) }]; },
    items: () => [{ key: '*', def: true }, ...A.cats],
    id: c => c.key,
    cell: c => c.def ? { title: A.T('adm_s_defaultprice'), sub: A.T('adm_default_note'), icon: 'pf-tag', quick: A.money(base) }
      : { title: c.label, cat: c.key, src: null, icon: 'pf-' + c.key, quick: prices[`cat|m|${c.key}`] != null ? A.money(prices[`cat|m|${c.key}`]) : '' },
    async load() {
      const mine = ++round, [p, s] = await Promise.all([A.call('getPrices'), A.call('getSettings')]);
      if (mine !== round) return;
      if (p.ok) prices = A.map(p.data);
      if (s.ok) base = s.data.defaultPrice;
      if (here('prices')) A.paint();
    },
  });

  let sales = {}, turn = 0;
  const live = x => x && (!x.ends || x.ends * 1000 > Date.now());
  function setSale(cat, percent, hours) {
    return A.change({
      key: 'sale ' + cat, from: sales[cat], to: percent ? { percent, ends: hours ? Date.now() / 1000 + hours * 3600 : undefined } : null,
      show: x => { if (x) sales[cat] = x; else delete sales[cat]; if (here('sales')) A.paint(); },
      call: () => A.call('setSale', cat, percent, hours),
    });
  }
  async function add() {
    let cat = 'all', p, h;
    const form = A.el('div', 'cbody'), pick = A.dropdown([['all', A.T('adm_every_category')], ...A.cats.map(c => [c.key, c.label])], cat, v => { cat = v; });
    const percent = A.input({ kind: 'int', min: 1, max: 100, placeholder: '%' }), hours = A.input({ kind: 'int', min: 1, max: 2160, placeholder: A.T('adm_no_end') });
    percent.classList.add('num2');
    hours.classList.add('num2');
    form.append(A.line(A.T('ui_category'), pick), A.line(A.T('adm_percent'), percent), A.line(A.T('adm_hours'), hours));
    form.valid = () => {
      p = percent.value();
      h = hours.value();
      percent.classList.toggle('is-bad', !p.ok || p.v == null);
      hours.classList.toggle('is-bad', !h.ok);
      return p.ok && p.v != null && h.ok;
    };
    if (!await A.ask(A.T('adm_new_sale'), '', A.T('adm_start_sale'), form)) return;
    const r = await setSale(cat, p.v, h.v);
    if (r.ok) A.toast(A.T('ui_saved'));
  }
  A.newSale = () => { A.go('sales'); add(); };
  A.screen('sales', {
    icon: 'pf-sale', title: 'adm_sales', kinds: ['sale'], flat: true, empty: 'adm_no_sales', nameHead: 'adm_on_what',
    built() {
      this.cols = [
        { label: A.T('adm_percent'), width: '7rem', make: () => { const b = A.el('b', 'num'); b.sync = x => A.txt(b, `${x.percent}%`); return b; } },
        { label: A.T('adm_ends'), width: '11rem', make: () => { const b = A.el('span', 'note'); b.sync = x => A.txt(b, x.ends ? A.when(x.ends) : A.T('adm_no_end')); return b; } },
        { label: '', width: '6rem', make: get => A.btn(A.T('adm_end'), 'btn-sm', () => setSale(get().key, null)) },
      ];
    },
    items: () => Object.keys(sales).filter(k => live(sales[k])).sort((a, b) => a === 'all' ? -1 : b === 'all' ? 1 : nameOf(a).localeCompare(nameOf(b))).map(key => ({ key, ...sales[key] })),
    id: x => x.key,
    cell: x => ({ title: nameOf(x.key), icon: x.key === 'all' ? 'pf-sale' : 'pf-' + x.key, quick: `${x.percent}%`, sub: A.layout === 'sides' ? (x.ends ? A.T('adm_until', A.when(x.ends)) : A.T('adm_no_end')) : '' }),
    actions: () => [A.btn(A.T('adm_new_sale'), 'btn-primary', add)],
    async load() {
      const mine = ++turn, r = await A.call('getSales');
      if (mine !== turn || !r.ok) return;
      sales = A.map(r.data);
      if (here('sales')) A.paint();
    },
  });
})();
