(() => {
  const LATEST = 12;
  let box = null, round = 0;
  const day = id => /^\d{8}-\d{6}$/.test(id) ? A.when(new Date(+id.slice(0, 4), +id.slice(4, 6) - 1, +id.slice(6, 8), +id.slice(9, 11), +id.slice(11, 13)).getTime() / 1000) : id;
  const note = t => A.txt(A.el('div', 'note'), t);
  const row = (a, b, cls) => {
    const e = A.el('div', 'ev', '<b></b><em></em>');
    A.txt(e.firstChild, a);
    A.txt(e.lastChild, b);
    if (cls) e.lastChild.className = cls;
    return e;
  };
  function part(title, nodes, button) {
    const p = A.el('section', 'part2', '<header><h3></h3></header>');
    A.txt(p.querySelector('h3'), title);
    if (button) p.firstChild.appendChild(button);
    p.append(...nodes);
    return p;
  }
  function draw(d) {
    const s = A.status || {}, b = A.map(s.bridges), m = A.map(s.moves), done = A.map(m.done), files = A.list(m.files);
    A.setState(s.open);
    const quick = A.el('div', 'bar');
    for (const [key, text] of [['pieces', 'adm_q_pieces'], ['players', 'adm_q_give'], ['stores', 'adm_q_store']]) quick.appendChild(A.btn(A.T(text), '', () => A.go(key)));
    const sales = Object.entries(A.map(d.sales)).filter(([, x]) => !x.ends || x.ends * 1000 > Date.now());
    const server = [row(A.T('adm_state'), A.T(s.open ? 'adm_open' : 'adm_closed'), s.open ? '' : 'bad')];
    if (!s.open) {
      server.push(note(A.T(A.has('adm_closed_' + s.why) ? 'adm_closed_' + s.why : 'adm_closed_note')));
      if (m.id || m.detail) server.push(note([m.id && day(m.id), m.detail].filter(Boolean).join(': ')));
    }
    if (d.players != null) server.push(row(A.T('adm_online'), d.players));
    for (const k of ['framework', 'inventory', 'creator']) if (b[k]) server.push(row(A.T('adm_b_' + k), b[k]));
    server.push(row(A.T('adm_version'), s.version ?? ''));
    const moves = files.length ? files.map(id => row(day(id), A.T(done[id] ? 'adm_done' : 'adm_waiting'), done[id] ? '' : 'bad')) : [note(A.T('adm_moves_none'))];
    const left = A.el('div', 'stack2'), right = A.el('div', 'stack2');
    left.append(
      part(A.T('adm_quick'), [quick]),
      part(A.T('adm_sales'), sales.length ? sales.map(([k, x]) => row(`${k === 'all' ? A.T('adm_every_category') : A.catLabel(k)} · ${x.percent}%`, x.ends ? A.T('adm_until', A.when(x.ends)) : A.T('adm_no_end'))) : [note(A.T('adm_no_sales'))], A.btn(A.T('adm_new_sale'), 'btn-sm', A.newSale)),
      part(A.T('adm_server'), server),
      part(A.T('adm_moves'), [...moves, note(A.T('adm_models_note'))]));
    const log = d.log.length ? d.log.map(r => {
      const e = A.el('div', 'ev');
      e.append(A.cell(A.sentence(r), r.who), A.txt(A.el('em'), A.when(r.at)));
      return e;
    }) : [note(A.T('adm_log_empty'))];
    right.append(part(A.T('adm_latest'), log, A.btn(A.T('adm_all_changes'), 'btn-sm', () => A.go('log'))));
    box.replaceChildren(left, right);
  }
  A.screen('home', {
    icon: 'pf-status', title: 'adm_home', kinds: ['piece', 'store', 'room', 'barber', 'surgeon', 'tattoo', 'setting', 'sale', 'price'], items: () => [], id: x => x, cell: () => ({}),
    free() { box = box || A.el('div', 'home'); return box; },
    built() { box = null; },
    async load() {
      const mine = ++round, [s, p, x, l] = await Promise.all([A.call('getStatus'), A.call('getPlayers'), A.call('getSales'), A.call('getLog', undefined, LATEST)]);
      if (mine !== round || !box) return;
      if (s.ok) A.status = s.data;
      draw({ players: p.ok ? A.list(p.data).length : null, sales: x.ok ? x.data : {}, log: l.ok ? A.list(l.data) : [] });
    },
  });
})();
