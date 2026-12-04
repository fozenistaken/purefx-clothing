(() => {
  function screen(kind, Name, icon, title) {
    const room = kind === 'room', shop = kind === 'barber' || kind === 'surgeon' || kind === 'tattoo', key = kind + 's', getter = room ? 'getRooms' : shop ? `get${Name}s` : 'getStores';
    let list = [], round = 0, jobs = [], normal = null, services = [];
    const looks = new Map();
    const marked = p => p.blip === false ? false : !!A.mark(p.blip) || (!room && normal !== false);
    const here = () => A.page() && A.page().key === key;
    const paint = () => { if (here()) A.paint(); };
    const labelOf = p => p.label || A.T(kind);
    const isScript = p => String(p.id).startsWith('script:');
    const isConfig = p => String(p.id).startsWith('config:');
    const fixed = p => isScript(p) || !!p.removed;
    const at = id => list.findIndex(p => p.id === id);
    const far = m => m >= 1000 ? `${(m / 1000).toFixed(1)} km` : `${Math.round(m)} m`;
    const validJob = v => /^[\w-]{1,40}$/.test(v || '');
    const full = p => {
      const out = { coords: { x: p.coords.x, y: p.coords.y, z: p.coords.z }, radius: p.radius };
      if (p.label) out.label = p.label;
      if (room) { out.job = p.job; out.minGrade = p.minGrade || 0; out.onDutyOnly = !!p.onDutyOnly; }
      if (shop && p.prices) out.prices = p.prices;
      if (A.mark(p.blip)) out.blip = A.mark(p.blip);
      else if (!room && p.blip === false) out.blip = false;
      return out;
    };
    async function where() {
      const r = await A.post('adminPlaces', { list: list.map(p => p.coords) });
      A.list(r.list).forEach((x, i) => { if (list[i]) { list[i].street = x.street; list[i].metres = x.metres; } });
      list.sort((a, b) => (a.removed ? 1 : 0) - (b.removed ? 1 : 0) || (a.metres ?? 0) - (b.metres ?? 0));
    }
    function save(id, changes) {
      const i = at(id);
      if (i < 0) return Promise.resolve({ ok: false });
      const from = { ...list[i] }, to = { ...from, ...changes, changed: true };
      return A.change({ key: `${kind} ${id}`, from, to, show: x => { const k = at(id); if (k >= 0) { list[k] = x; paint(); } }, call: () => A.call('set' + Name, id, full(to)) });
    }
    async function back(id) {
      const r = await A.call('reset' + Name, id);
      if (r.ok) load(); else A.toast(A.why(r.why), true);
    }
    async function remove(id) {
      const p = list[at(id)];
      if (!p || !await A.ask(A.T('adm_remove_title', labelOf(p)), A.T(isConfig(p) ? 'adm_remove_config' : 'adm_remove_own'), A.T('adm_remove'))) return;
      A.change({ key: `${kind} ${id}`, from: list.slice(), to: isConfig(p) ? list.map(x => x.id === id ? { ...x, removed: true } : x) : list.filter(x => x.id !== id), show: x => { list = x; paint(); }, call: () => A.call('remove' + Name, id) });
    }
    async function mine() {
      const c = await A.post('adminHere');
      if (typeof c.x === 'number') return { x: c.x, y: c.y, z: c.z };
      A.toast(A.T('adm_why_failed'), true);
      return null;
    }
    async function move(id) {
      const coords = await mine();
      if (!coords) return;
      const r = await save(id, { coords, metres: 0 });
      if (r.ok) { A.toast(A.T('adm_moved')); await where(); paint(); }
    }
    async function add() {
      let job;
      if (room) {
        const form = A.el('div', 'cbody'), field = A.input({ kind: 'text', max: 40, placeholder: A.T('adm_job_name') });
        form.append(field);
        if (jobs.length) {
          const chips = A.el('div', 'bar');
          for (const j of jobs) chips.appendChild(A.btn(j, 'btn-sm', () => field.set(j, true)));
          form.append(chips);
        }
        form.valid = () => { job = field.input.value.trim(); field.classList.toggle('is-bad', !validJob(job)); return validJob(job); };
        if (!await A.ask(A.T('adm_room_job'), '', A.T('adm_add_here'), form)) return;
      }
      const coords = await mine();
      if (!coords) return;
      const r = await A.call('set' + Name, null, room ? { coords, radius: 2, job, minGrade: 0, onDutyOnly: false } : { coords, radius: 3 });
      if (!r.ok) { A.toast(A.why(r.why), true); return; }
      await load();
      A.toast(A.T('adm_added'));
      if (here()) A.open(r.data);
    }
    const mapBtn = get => A.icon('pf-place', A.T('adm_mark'), () => { const p = get(); A.post('adminMark', { x: p.coords.x, y: p.coords.y }); A.toast(A.T('adm_marked')); });

    const wrap = (make, off) => get => {
      const box = A.el('div', 'slot'), c = make(get);
      box.appendChild(c);
      box.sync = p => { const none = off(p); box.classList.toggle('is-none', none); if (!none && c.sync) c.sync(p); };
      return box;
    };
    const radius = wrap(get => { const f = A.input({ kind: 'int', min: 1, max: 10, onSave: v => v == null ? f.set(Math.round(get().radius), true) : save(get().id, { radius: v }) }); f.classList.add('num2'); f.sync = p => f.set(Math.round(p.radius)); return f; }, fixed);
    const blip = wrap(get => { const c = A.check('', true, v => {
      const p = get(), own = A.mark(p.blip);
      if (own) looks.set(p.id, own);
      save(p.id, { blip: v ? looks.get(p.id) || (room || normal === false ? A.normalMark(normal) : undefined) : room ? undefined : false });
    }); c.sync = p => c.set(marked(p)); return c; }, fixed);
    const job = wrap(get => { const f = A.input({ kind: 'text', max: 40, placeholder: A.T('adm_job_name'), onSave: v => { if (validJob(v)) save(get().id, { job: v }); else f.classList.add('is-bad'); } }); f.sync = p => f.set(p.job); return f; }, fixed);
    const grade = wrap(get => { const f = A.input({ kind: 'int', min: 0, max: 1000, onSave: v => save(get().id, { minGrade: v || 0 }) }); f.classList.add('num2'); f.sync = p => f.set(p.minGrade || 0); return f; }, fixed);
    const duty = wrap(get => { const c = A.check('', false, v => save(get().id, { onDutyOnly: v })); c.sync = p => c.set(p.onDutyOnly); return c; }, fixed);
    const acts = get => {
      const box = A.el('div', 'acts2'), m = A.icon('pf-here', A.T('adm_move'), () => move(get().id)), r = A.icon('pf-turn-left', A.T('adm_back_config'), () => back(get().id)), x = A.icon('pf-close', A.T('adm_remove'), () => remove(get().id), 'bad');
      const put = A.btn(A.T('adm_put_back'), 'btn-sm', () => back(get().id)), pin = mapBtn(get);
      box.append(put, m, pin, r, x);
      box.sync = p => { put.hidden = !p.removed; pin.hidden = !!p.removed; m.hidden = x.hidden = fixed(p); r.hidden = fixed(p) || !isConfig(p) || !p.changed; };
      return box;
    };

    A.finders.push(async q => A.list((await A.call(getter)).data).filter(p => p.label && p.label.toLowerCase().includes(q)).map(p => ({ icon, text: p.label, sub: A.T(title), go: () => A.go(key, p.id) })));
    A.screen(key, {
      icon, title, detailFirst: true, kinds: [kind, 'setting'],
      built() {
        this.cols = [...(room ? [{ label: A.T('ui_job'), width: '8rem', make: job }, { label: A.T('adm_grade'), width: '6.5rem', make: grade }, { label: A.T('adm_duty'), width: '5rem', make: duty }, { label: A.T('adm_blip'), width: '5rem', make: blip }] : [{ label: A.T('adm_radius'), width: '6.5rem', make: radius }, { label: A.T('adm_blip'), width: '6rem', make: blip }]), { label: '', width: '10.5rem', make: acts }];
        list = [];
      },
      items: () => list, id: p => p.id, detailState: p => p.removed ? 'removed' : '',
      cell: p => ({ title: labelOf(p), sub: [p.removed ? A.T('adm_gone') : '', p.street, p.metres == null ? '' : far(p.metres), isScript(p) ? A.T('adm_from_script', p.id.split(':')[1]) : ''].filter(Boolean).join(' · '), icon, off: p.removed, quick: p.metres == null ? '' : far(p.metres) }),
      detail(get) {
        const p = get(), nodes = [];
        if (isScript(p)) return { nodes: [A.txt(A.el('div', 'note'), A.T('adm_script_note', p.id.split(':')[1]))] };
        if (p.removed) return { nodes };
        const name = A.input({ kind: 'text', max: 40, placeholder: A.T(kind), onSave: v => save(get().id, { label: v || undefined }) });
        nodes.push(A.line(A.T('adm_name'), name));
        const prices = shop ? services.map(s => {
          const f = A.input({ kind: 'int', min: 0, max: 10000000, placeholder: String(s.price), onSave: v => {
            const own = { ...(get().prices || {}) };
            if (v == null) delete own[s.key]; else own[s.key] = v;
            save(get().id, { prices: Object.keys(own).length ? own : undefined });
          } });
          f.classList.add('num2');
          nodes.push(A.line(A.T(`creator_svc_${kind}_${s.key}`), f));
          return [s.key, f];
        }) : [];
        const size = room ? radius(get) : null;
        if (size) nodes.push(A.line(A.T('adm_radius'), size));
        const marks = A.markFields(() => A.mark(get().blip), () => A.normalMark(normal), v => save(get().id, { blip: !room && normal !== false && A.sameMark(v, A.normalMark(normal)) ? undefined : v })).map(([text, f]) => { const l = A.line(text, f); nodes.push(l); return [l, f]; });
        return { nodes, sync(x) { name.set(x.label); for (const [k, f] of prices) f.set(x.prices && x.prices[k] != null ? x.prices[k] : ''); if (size) size.sync(x); for (const [l, f] of marks) { l.hidden = !marked(x); f.sync(); } } };
      },
      actions: () => [A.btn(A.T('adm_add_here'), 'btn-primary', add)],
      load,
    });
    async function load() {
      const mineTurn = ++round, [r, s] = await Promise.all([A.call(getter, true), A.call(shop ? 'getShopServices' : 'getSettings')]);
      if (mineTurn !== round) return;
      if (!r.ok) { A.toast(A.why(r.why), true); return; }
      list = A.list(r.data);
      if (s.ok && shop) { services = A.list(s.data[kind].services); normal = s.data[kind].blip; }
      else if (s.ok) normal = s.data.blip;
      if (s.ok && !shop) jobs = [...new Set([...Object.values(A.map(s.data.jobGroups)).flatMap(A.list), ...list.map(p => p.job)])].filter(Boolean).sort();
      await where();
      if (mineTurn === round) paint();
    }
  }
  screen('store', 'Store', 'pf-store', 'adm_stores');
  screen('room', 'Room', 'pf-door', 'adm_rooms');
  screen('barber', 'Barber', 'pf-barber', 'adm_barbers');
  screen('surgeon', 'Surgeon', 'pf-surgeon', 'adm_surgeons');
  screen('tattoo', 'Tattoo', 'pf-tattoo', 'adm_tattoos');
})();
