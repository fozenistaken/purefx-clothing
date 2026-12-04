(() => {
  let groups = {}, presets = {}, round = 0, draft = null;
  const copy = v => JSON.parse(JSON.stringify(v));
  const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
  const validJob = v => /^[\w-]{1,40}$/.test(v || '');
  const validGroup = v => /^\w{1,20}$/.test(v || '');
  const tidy = v => Object.fromEntries(Object.entries(A.map(v)).map(([k, x]) => [k, A.list(x)]));
  const here = k => A.page() && A.page().key === k;

  function setGroups(edit) {
    const from = groups, to = copy(groups);
    edit(to);
    return A.change({
      key: 'jobGroups', from, to,
      show: x => { groups = x; if (here('jobs')) A.paint(); },
      call: async () => {
        const r = await A.call('getSettings');
        if (!r.ok) return r;
        const now = tidy(r.data.jobGroups);
        edit(now);
        return A.call('setSetting', 'jobGroups', now);
      },
    }).then(r => { if (r.ok) load(); });
  }
  async function newGroup() {
    let name;
    const form = A.el('div', 'cbody'), f = A.input({ kind: 'text', max: 20, placeholder: A.T('adm_name') });
    form.append(f);
    form.valid = () => { name = f.input.value.trim(); const ok = validGroup(name) && !groups[name]; f.classList.toggle('is-bad', !ok); return ok; };
    if (await A.ask(A.T('adm_new_group'), '', A.T('adm_add'), form)) { setGroups(g => { g[name] = g[name] || []; }); A.open(name); }
  }
  function groupDetail(get) {
    const name = get().name, chips = A.el('div', 'bar');
    const add = A.input({ kind: 'text', max: 40, placeholder: A.T('adm_add_job'), onSave: v => {
      if (v == null) return;
      if (!validJob(v)) { add.classList.add('is-bad'); return; }
      add.set(null, true);
      if (!get().jobs.includes(v)) setGroups(g => { g[name] = g[name] || []; if (!g[name].includes(v)) g[name].push(v); });
    } });
    return {
      nodes: [A.txt(A.el('div', 'grp'), A.T('adm_job_groups')), chips, add],
      foot: [A.btn(A.T('adm_show_pieces'), '', () => A.pieceFilter('job:' + name)), A.btn(A.T('adm_remove'), 'btn-danger', async () => {
        if (await A.ask(A.T('adm_remove_title', name), A.T('adm_group_text'), A.T('adm_remove'))) setGroups(g => { delete g[name]; });
      })],
      sync(x) {
        A.keep(chips, x.jobs.map(job => [job, () => {
          const c = A.el('span', 'chip', `<b></b><button>${A.use('pf-close')}</button>`);
          A.txt(c.firstChild, job);
          c.lastChild.title = A.T('adm_remove');
          c.lastChild.onclick = () => setGroups(g => { g[name] = (g[name] || []).filter(j => j !== job); });
          return c;
        }]));
        chips.hidden = !x.jobs.length;
      },
    };
  }
  A.screen('jobs', {
    icon: 'pf-job', title: 'adm_job_pieces', kinds: ['setting'], nameHead: 'adm_job', detail: groupDetail,
    built() {
      this.cols = [{ label: A.T('adm_worn_by'), width: '22rem', make: () => { const s = A.el('span', 'note'); s.sync = x => A.txt(s, x.jobs.join(', ') || A.T('adm_nobody')); return s; } }];
      if (A.layout === 'sides') this.cols = [];
    },
    items: () => Object.keys(groups).sort().map(name => ({ name, jobs: groups[name] })),
    id: x => x.name,
    cell: x => ({ title: x.name, icon: 'pf-job', sub: A.layout === 'sides' ? x.jobs.join(', ') : '' }),
    actions: () => [A.btn(A.T('adm_new_group'), 'btn-primary', newGroup)],
    load,
  });

  const list = () => {
    const out = Object.keys(presets).sort().flatMap(job => presets[job].map(p => ({ id: JSON.stringify([job, p.model, p.name]), job, p })));
    if (draft && !draft.was) out.unshift({ id: 'new', job: draft.job, p: draft, fresh: true });
    return out;
  };
  const slotOf = cat => { const s = A.slots.find(x => A.list(x.cats).includes(cat)); return s ? s.key : 'undershirt'; };
  const catOf = slot => { const s = A.slots.find(x => x.key === slot); return s ? A.list(s.cats)[0] : slot === 'undershirt' ? 'gear' : 'tops'; };
  const slotLabel = slot => slot === 'undershirt' ? A.T('ui_undershirt') : slot === 'arms' ? A.T('ui_arms') : (A.slots.find(s => s.key === slot) || { label: slot }).label;
  const prefixOf = cat => (A.cats.find(c => c.key === cat) || {}).prefix;

  async function setPresets(edit) {
    const r = await A.call('getSettings');
    if (!r.ok) return r;
    const now = tidy(r.data.roomPresets);
    if (!edit(now)) return { ok: false, why: 'changed' };
    for (const job of Object.keys(now)) if (!now[job].length) delete now[job];
    return A.call('setSetting', 'roomPresets', now);
  }
  async function store(d, remove) {
    const r = await setPresets(all => {
      let at = -1;
      if (d.was) {
        at = (all[d.wasJob] || []).findIndex(p => same(p, d.was));
        if (at < 0) return false;
        all[d.wasJob].splice(at, 1);
      }
      if (remove) return true;
      const to = all[d.job] = all[d.job] || [];
      to.splice(d.was && d.job === d.wasJob ? at : to.length, 0, { name: d.name, model: d.model, pieces: d.pieces });
      return true;
    });
    if (!r.ok) { A.toast(r.why === 'changed' ? A.T('adm_uniform_changed') : A.why(r.why), true); if (r.why === 'changed') { draft = null; load(); } return; }
    draft = null;
    A.toast(A.T(remove ? 'ui_deleted' : 'ui_saved'));
    if (here('uniforms')) A.open(null);
    load();
  }
  function uniform(get) {
    const x = get();
    if (!x.fresh) draft = { job: x.job, wasJob: x.job, was: copy(x.p), name: x.p.name, model: x.p.model, pieces: copy(A.map(x.p.pieces)) };
    const d = draft, parts = A.el('div', 'cbody'), hands = A.el('div', 'cbody');
    const job = A.input({ kind: 'text', max: 40, value: d.job, placeholder: A.T('adm_job_name'), onSave: v => { d.job = v || ''; } });
    const name = A.input({ kind: 'text', max: 40, value: d.name, onSave: v => { d.name = v || ''; } });
    const model = A.seg([['m', A.T('adm_male')], ['f', A.T('adm_female')]], d.model, g => { if (g !== d.model) { d.model = g; d.pieces = {}; draw(); } });
    function part(slot) {
      const v = d.pieces[slot], cat = catOf(slot), e = A.el('div', 'part', '<span class="th"></span>');
      A.thumb(e.firstChild, cat, slot === 'arms' || !prefixOf(cat) ? null : A.picSrc(d.model, v[0], prefixOf(cat), v[1], v[2] || 0));
      e.append(A.cell(slotLabel(slot), `${v[0] || A.T('ui_rockstar')} ${v[1]} · ${A.T('adm_colour', (v[2] || 0) + 1)}`), A.icon('pf-close', A.T('adm_remove'), () => { delete d.pieces[slot]; draw(); }));
      return e;
    }
    function byHand(slot) {
      const line = A.el('div', 'line three', '<b></b>');
      A.txt(line.firstChild, slotLabel(slot));
      const coll = A.input({ kind: 'text', max: 64, placeholder: A.T('ui_rockstar') }), li = A.input({ kind: 'int', min: 0, max: 4095, placeholder: A.T('adm_number') }), tex = A.input({ kind: 'int', min: 1, max: 26, placeholder: A.T('ui_colour') });
      line.append(coll, li, tex, A.icon('pf-plus', A.T('adm_add'), () => {
        const c = coll.input.value.trim(), n = li.value(), t = tex.value(), okC = /^\w*$/.test(c);
        coll.classList.toggle('is-bad', !okC);
        li.classList.toggle('is-bad', !n.ok || n.v == null);
        tex.classList.toggle('is-bad', !t.ok);
        if (!okC || !n.ok || n.v == null || !t.ok) return;
        d.pieces[slot] = [c, n.v, (t.v || 1) - 1];
        draw();
      }));
      return line;
    }
    function draw() {
      A.keep(parts, Object.keys(d.pieces).map(s => [s + JSON.stringify(d.pieces[s]) + d.model, () => part(s)]));
      A.keep(hands, ['undershirt', 'arms'].filter(s => !d.pieces[s]).map(s => [s, () => byHand(s)]));
      if (here('uniforms')) A.paint();
    }
    const add = A.btn(A.T('adm_add_piece'), 'btn-wide', async () => {
      const v = await A.pickPiece({ g: d.model, title: d.name || A.T('adm_new_uniform'), yes: A.T('adm_add') });
      if (!v || draft !== d) return;
      d.pieces[slotOf(v.cat)] = [v.coll, v.li, v.tex];
      draw();
    });
    const save = A.btn(A.T('ui_save'), 'btn-primary', () => {
      d.job = job.input.value.trim();
      d.name = name.input.value.trim();
      job.classList.toggle('is-bad', !validJob(d.job));
      name.classList.toggle('is-bad', !d.name);
      if (!validJob(d.job) || !d.name) return;
      if (!Object.keys(d.pieces).length) { A.toast(A.T('adm_no_parts'), true); return; }
      store(d);
    });
    const del = A.btn(A.T('ui_delete'), 'btn-danger', async () => {
      if (!d.was) { draft = null; A.open(null); return; }
      if (await A.ask(A.T('adm_remove_title', d.was.name), '', A.T('ui_delete'))) store(d, true);
    });
    setTimeout(draw, 0);
    return { nodes: [A.line(A.T('ui_job'), job), A.line(A.T('adm_name'), name), model, parts, add, hands], foot: [save, del] };
  }
  A.screen('uniforms', {
    icon: 'pf-hanger', title: 'ui_presets', kinds: ['setting'], detail: uniform, empty: 'adm_no_uniforms',
    built() {
      const text = (w, label, f) => ({ label, width: w, make: () => { const s = A.el('span', 'note'); s.sync = x => A.txt(s, f(x)); return s; } });
      this.cols = A.layout === 'sides' ? [] : [text('10rem', A.T('ui_job'), x => x.job), text('6rem', A.T('ui_model'), x => A.T(x.p.model === 'f' ? 'adm_female' : 'adm_male'))];
      draft = null;
    },
    items: list, id: x => x.id,
    cell: x => ({ title: x.p.name || A.T('adm_new_uniform'), icon: 'pf-hanger', sub: A.layout === 'sides' ? x.job : '' }),
    actions: () => [A.btn(A.T('adm_new_uniform'), 'btn-primary', () => { draft = { job: '', name: '', model: A.g, pieces: {} }; A.open('new'); A.redoDetail(); })],
    look(x) {
      const pieces = draft && (x.fresh || (draft.was && same(draft.was, x.p))) ? draft : x.p;
      const part = slot => { const c = A.cats.find(y => y.key === catOf(slot)); return c && slot !== 'arms' ? A.partOf(c) : null; };
      return { g: pieces.model, worn: Object.entries(A.map(pieces.pieces)).map(([s, v]) => ({ key: part(s) && `${pieces.model}:${v[0] || 'base'}:${part(s)}:${v[1]}`, tex: v[2] || 0 })).filter(v => v.key) };
    },
    hide() { draft = null; },
    load,
  });

  async function load() {
    const mine = ++round, r = await A.call('getSettings');
    if (mine !== round) return;
    if (!r.ok) { A.toast(A.why(r.why), true); return; }
    groups = tidy(r.data.jobGroups);
    presets = tidy(r.data.roomPresets);
    if (here('jobs') || here('uniforms')) A.paint();
  }
})();
