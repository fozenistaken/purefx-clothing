(() => {
  let people = [], query = '', round = 0, wearNow = false, tools = null;
  const clothes = new Map();
  const here = () => A.page() && A.page().key === 'players';
  const idOf = p => `${p.src} ${p.char}`;
  const opts = p => ({ char: p.char });
  const slotInfo = slot => {
    const s = A.slots.find(x => x.key === slot), cat = s && A.list(s.cats)[0], c = A.cats.find(x => x.key === cat);
    return [cat || 'tops', c && c.prefix];
  };
  const keyOf = x => {
    const c = A.cats.find(y => y.key === slotInfo(x.slot)[0]);
    return c ? `${x.g}:${x.coll || 'base'}:${A.partOf(c)}:${x.li}` : null;
  };

  function refused(r) {
    if (r.ok || r.why !== 'player') return;
    if (here()) A.open(null);
    load();
  }
  async function fill(p) {
    const [w, b, now] = await Promise.all([A.call('getWorn', p.src), A.call('getClothes', p.src), A.call('getPlayers')]);
    if (now.ok && !A.list(now.data).some(x => idOf(x) === idOf(p))) {
      A.toast(A.T('adm_why_player'), true);
      refused({ ok: false, why: 'player' });
      return;
    }
    const m = A.map(w.data);
    clothes.set(idOf(p), { worn: w.ok ? A.slots.map(s => m[s.key]).filter(Boolean) : [], bag: b.ok ? A.list(b.data).map(x => x.piece).filter(Boolean) : [] });
    if (here()) A.paint();
  }
  function detail(get) {
    const p = get(), body = A.el('div', 'cbody');
    const strip = A.btn(A.T('adm_take_all_off'), '', async () => {
      const r = await A.call('takeOffAll', p.src, opts(p));
      if (!r.ok) A.toast(A.why(r.why), true);
      refused(r);
      if (r.ok || r.why !== 'player') fill(p);
    });
    const give = A.btn(A.T('adm_give'), 'btn-primary', () => {
      A.pickPiece({
        g: p.g, title: p.name, yes: A.T('adm_give'), extra: A.check(A.T('ui_wear_now'), wearNow, v => { wearNow = v; }),
        stay: async v => {
          const r = await A.call('give', p.src, { key: v.key, tex: v.tex }, wearNow, opts(p));
          A.toast(r.ok ? A.T('ui_given') : A.why(r.why), !r.ok);
        },
      }).then(v => { if (v !== undefined && here()) fill(p); });
    });
    const row = (x, where) => {
      const [cat, prefix] = slotInfo(x.slot), e = A.el('div', 'part', '<span class="th"></span>');
      A.thumb(e.firstChild, cat, prefix ? A.picSrc(x.g, x.coll, prefix, x.li, x.tex) : null);
      e.append(A.cell(x.label || A.catLabel(cat), `${x.coll || A.T('ui_rockstar')} ${x.li} · ${A.T('adm_colour', (x.tex || 0) + 1)}`), A.btn(A.T('adm_take'), 'btn-sm', async () => {
        if (!await A.ask(A.T('adm_take_title', x.label || A.catLabel(cat)), A.T('adm_take_text', p.name), A.T('adm_take'))) return;
        const c = clothes.get(idOf(p));
        if (!c) return;
        refused(await A.change({ key: 'take ' + x.uid, from: c[where], to: c[where].filter(y => y !== x), show: v => { c[where] = v; if (here()) A.paint(); }, call: () => A.call('take', p.src, x.uid, opts(p)) }));
      }));
      return e;
    };
    fill(p);
    return {
      nodes: [body], foot: [strip, give],
      sync() {
        const c = clothes.get(idOf(p)) || { worn: [], bag: [] };
        const part = (title, list, where) => [A.note('grp', A.T(title)), ...(list.length ? list.map(x => [where + x.uid, () => row(x, where)]) : [[where + ' none', () => A.txt(A.el('div', 'note'), A.T('ui_nothing'))]])];
        A.keep(body, [...part('adm_worn', c.worn, 'worn'), ...part('adm_pockets', c.bag, 'bag')]);
        strip.disabled = !c.worn.length;
      },
    };
  }
  async function load() {
    const mine = ++round, r = await A.call('getPlayers');
    if (mine !== round) return;
    if (!r.ok) { A.toast(A.why(r.why), true); return; }
    people = A.list(r.data);
    if (here()) A.paint();
  }

  A.finders.push(async q => A.list((await A.call('getPlayers')).data).filter(p => `${p.name} ${p.char}`.toLowerCase().includes(q)).map(p => ({ icon: 'pf-people', text: p.name, sub: `${A.T('adm_players')} · ${p.src}`, go: () => { people = people.some(x => idOf(x) === idOf(p)) ? people : [...people, p]; query = ''; tools = null; A.go('players', idOf(p)); } })));
  A.screen('players', {
    icon: 'pf-people', title: 'adm_players', detail,
    built() {
      const text = (w, label, f) => ({ label, width: w, make: () => { const s = A.el('span', 'note'); s.sync = p => A.txt(s, f(p)); return s; } });
      this.cols = A.layout === 'sides' ? [] : [text('9rem', A.T('adm_character'), p => p.char), text('6rem', A.T('ui_model'), p => A.T(p.g === 'f' ? 'adm_female' : 'adm_male')), text('4rem', A.T('adm_id'), p => p.src)];
      tools = null;
      clothes.clear();
    },
    items: () => people.filter(p => !query || `${p.name} ${p.char} ${p.src}`.toLowerCase().includes(query)),
    id: idOf,
    cell: p => ({ title: p.name, sub: A.layout === 'sides' ? `${p.char} · ${A.T(p.g === 'f' ? 'adm_female' : 'adm_male')}` : '', about: p.char, icon: 'pf-people', quick: p.src }),
    tools() {
      if (!tools) {
        tools = A.search(q => { query = q; A.paint(); });
        tools.input.placeholder = A.T('adm_find_player');
        tools.input.value = query;
      }
      return [tools];
    },
    look(p) {
      const c = clothes.get(idOf(p));
      return c ? { g: p.g, worn: c.worn.map(x => ({ key: keyOf(x), tex: x.tex || 0 })).filter(x => x.key) } : null;
    },
    load,
  });
})();
