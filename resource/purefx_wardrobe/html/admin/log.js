(() => {
  const PAGE = 50;
  const KINDS = { prices: /^set(Price|Prices|Sale)$/, pieces: /^(set|reset)Pieces?$/, places: /(Store|Room|Barber|Surgeon|Tattoo)$/, people: /^(give|take|takeOff|takeOffAll|wear|open[A-Z]\w*|[a-z]+)$/, settings: /Setting$/ };
  let rows = [], query = '', kind = '*', end = true, tools = null, round = 0;

  const detail = row => {
    if (typeof row.detail !== 'string') return A.map(row.detail);
    try { return A.map(JSON.parse(row.detail)); } catch { return {}; }
  };
  const place = (id, d) => (d && d.label) || id || (d && d.coords ? `${Math.round(d.coords.x)}, ${Math.round(d.coords.y)}` : '');
  const value = v => v === true ? A.T('adm_on') : v === false ? A.T('adm_off') : v != null && typeof v === 'object' ? JSON.stringify(v) : String(v ?? '');
  const FIELD = { hidden: 'adm_f_hidden', job: 'adm_f_job', label: 'adm_f_label', description: 'adm_f_description', weight: 'adm_f_weight', colours: 'adm_f_colours', notForSale: 'adm_f_notforsale' };
  const fields = changes => Object.entries(A.map(changes)).map(([k, v]) => `${FIELD[k] ? A.T(FIELD[k]) : k}: ${value(v)}`).join(', ');
  const price = v => v == null ? A.T('adm_none') : A.money(v);
  const many = v => Array.isArray(v) ? v.length : A.map(v).count ?? 1;

  const target = d => d.target ? `${d.target.name} (${d.target.char})` : d[1];
  const piece = (d, ref) => d.note ? `${d.note.label} · ${A.pieceName(d.note)}` : A.pieceName(ref);

  const SAY = {
    setPrice: d => [A.pieceName(d[1]), price(d[2])],
    setPrices: d => [many(d[1]), price(d[2])],
    setSale: d => [d[1] === 'all' ? A.T('ui_all') : A.catLabel(d[1]), d[2] ? `${d[2]}%` : A.T('adm_none')],
    setPiece: d => [A.pieceName(d[1]), fields(d[2])],
    setPieces: d => [many(d[1]), fields(d[2])],
    resetPiece: d => [A.pieceName(d[1])],
    resetPieces: d => [many(d[1])],
    setStore: d => [place(d[1], d[2])],
    removeStore: d => [d[1]],
    resetStore: d => [d[1]],
    setRoom: d => [place(d[1], d[2])],
    removeRoom: d => [d[1]],
    resetRoom: d => [d[1]],
    setBarber: d => [place(d[1], d[2])],
    removeBarber: d => [d[1]],
    resetBarber: d => [d[1]],
    setSurgeon: d => [place(d[1], d[2])],
    removeSurgeon: d => [d[1]],
    resetSurgeon: d => [d[1]],
    setTattoo: d => [place(d[1], d[2])],
    removeTattoo: d => [d[1]],
    resetTattoo: d => [d[1]],
    setSetting: d => [A.T('adm_s_' + d[1].toLowerCase()), value(d[2])],
    resetSetting: d => [A.T('adm_s_' + d[1].toLowerCase())],
    give: d => [piece(d, d[2]), target(d)],
    take: d => [piece(d, d[2]), target(d)],
    wear: d => [target(d)],
    takeOff: d => [d[2], target(d)],
    takeOffAll: d => [target(d)],
    openStore: d => [target(d)],
    openRoom: d => [target(d)],
    openScreen: d => [target(d)],
    openInventory: d => [target(d)],
  };
  A.sentence = row => {
    const d = detail(row), say = SAY[row.what];
    if (!say || !A.has('adm_do_' + row.what.toLowerCase())) return d.target ? `${row.what} · ${target(d)}` : row.what;
    try { return A.T('adm_do_' + row.what.toLowerCase(), ...say(d)); } catch { return row.what; }
  };

  const text = r => `${A.sentence(r)} ${r.who} ${A.when(r.at)}`.toLowerCase();
  async function load(older) {
    const mine = ++round, before = older && rows.length ? rows[rows.length - 1].id : undefined, r = await A.call('getLog', before, PAGE);
    if (mine !== round) return;
    if (!r.ok) { A.toast(A.why(r.why), true); return; }
    const page = A.list(r.data);
    rows = older ? rows.concat(page) : page;
    end = page.length < PAGE;
    if (tools) tools.more.hidden = end;
    if (A.page().key === 'log') A.paint();
  }
  A.screen('log', {
    icon: 'pf-log', title: 'adm_log', kinds: ['piece', 'store', 'room', 'barber', 'surgeon', 'tattoo', 'setting', 'sale', 'price'], flat: 'always', empty: 'adm_log_empty', nameHead: 'adm_what',
    built() {
      const col = (w, label, f) => ({ label, width: w, make: () => { const s = A.el('span', 'note num'); s.sync = r => A.txt(s, f(r)); return s; } });
      this.cols = [col('12rem', A.T('adm_who'), r => r.who), col('9rem', A.T('adm_when'), r => A.when(r.at))];
      tools = null;
      rows = [];
      query = '';
      kind = '*';
    },
    items: () => rows.filter(r => (kind === '*' || KINDS[kind].test(r.what)) && (!query || text(r).includes(query))),
    id: r => String(r.id),
    cell: r => ({ title: A.sentence(r), icon: 'pf-log', sub: A.layout === 'sides' ? `${r.who} · ${A.when(r.at)}` : '' }),
    tools() {
      if (!tools) {
        const f = A.search(q => { query = q; A.paint(); }), more = A.btn(A.T('adm_older'), 'btn-sm', () => load(true));
        const pick = A.dropdown([['*', A.T('adm_every_change')], ['prices', A.T('ui_prices')], ['pieces', A.T('adm_pieces')], ['places', A.T('adm_g_places')], ['people', A.T('adm_players')], ['settings', A.T('adm_rules')]], '*', k => { kind = k; A.paint(); });
        more.hidden = end;
        tools = { nodes: [pick, f, more], more };
      }
      return tools.nodes;
    },
    load: () => load(false),
  });
})();
