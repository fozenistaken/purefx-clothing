(() => {
  const PAY = [['cash,bank', 'adm_pay_cb'], ['bank,cash', 'adm_pay_bc'], ['cash', 'adm_pay_c'], ['bank', 'adm_pay_b']];
  const CAMS = [['full', 'ui_cam_full'], ['face', 'ui_cam_face'], ['torso', 'ui_cam_torso'], ['hands', 'cat_gloves'], ['legs', 'ui_cam_legs'], ['feet', 'ui_cam_feet']];
  const SHOWS = [['id', 'adm_show_id'], ['name', 'adm_show_name']];
  const NUMBERS = { maxBasket: [1, 100], itemWeight: [0, 5000], maxOwned: [1, 1000] };
  const RULES = [['starterEnabled', 'pf-hanger', 'adm_first_on'], ['starterRequired', 'pf-check', 'adm_first_parts'], ['payWith', 'pf-tag', 'adm_s_paywith'], ['maxBasket', 'pf-store', 'adm_s_maxbasket'], ['itemWeight', 'pf-bags', 'adm_s_itemweight'], ['maxOwned', 'pf-tops', 'adm_s_maxowned'], ['giveShows', 'pf-people', 'adm_s_giveshows'], ['blip', 'pf-place', 'adm_s_blip']];
  let s = null, round = 0;
  const here = k => A.page() && A.page().key === k;
  const paint = () => { if (here('rules') || here('categories')) A.paint(); };

  const set = (name, value) => A.change({ key: 'setting ' + name, from: s[name], to: value, show: v => { s[name] = v; paint(); }, call: () => A.call('setSetting', name, value) });
  async function reset(name) {
    const r = await A.call('resetSetting', name);
    if (!r.ok) { A.toast(A.why(r.why), true); return; }
    if (name === 'categories') await A.learn();
    load();
  }
  const required = () => A.list(s.starterRequired);

  function value(get) {
    const name = get().name, box = A.el('div', 'slot');
    let c;
    if (name === 'starterEnabled') { c = A.check('', false, v => set(name, v)); c.sync = () => c.set(s[name]); }
    else if (name === 'payWith') { c = A.dropdown(PAY.map(([v, k]) => [v, A.T(k)]), '', v => set(name, v.split(','))); c.sync = () => c.set(A.list(s[name]).join(',')); }
    else if (name === 'giveShows') { c = A.dropdown(SHOWS.map(([v, k]) => [v, A.T(k)]), '', v => set(name, v)); c.sync = () => c.set(s[name]); }
    else if (name === 'blip') {
      let last = null;
      c = A.el('div', 'bar marks');
      const on = A.check('', false, v => { last = A.mark(s.blip) || last; set('blip', v ? A.normalMark(last) : false); });
      const fields = A.markFields(() => A.mark(s.blip), () => A.normalMark(s.blip || last), v => set('blip', v));
      c.append(on, ...fields.map(([text, f]) => { f.pair = A.el('span', 'slot', '<span class="note"></span>'); A.txt(f.pair.firstChild, text); f.pair.appendChild(f); return f.pair; }));
      c.sync = () => { on.set(!!s.blip); for (const [, f] of fields) { f.pair.hidden = !s.blip; f.sync(); } };
    } else if (NUMBERS[name]) {
      c = A.input({ kind: 'int', min: NUMBERS[name][0], max: NUMBERS[name][1], onSave: v => v == null ? c.set(s[name], true) : set(name, v) });
      c.classList.add('num2');
      c.sync = () => c.set(s[name]);
    } else {
      c = A.el('div', 'bar');
      const buttons = A.slots.map(x => {
        const b = A.btn(x.label, 'btn-sm', () => set(name, A.slots.map(y => y.key).filter(k => k === x.key ? !required().includes(k) : required().includes(k))));
        c.appendChild(b);
        return [x.key, b];
      });
      c.sync = () => buttons.forEach(([k, b]) => { const on = required().includes(k); b.classList.toggle('btn-primary', on); b.setAttribute('aria-pressed', on); });
    }
    box.appendChild(c);
    box.sync = () => { if (s) c.sync(); };
    return box;
  }
  A.screen('rules', {
    icon: 'pf-rules', title: 'adm_rules', kinds: ['setting'], flat: true,
    built() { this.cols = [{ label: A.T('adm_value'), width: '26rem', wide: true, plain: true, make: value }, { label: '', width: '2.5rem', make: get => A.layout === 'sides' ? A.btn(A.T('adm_back_config'), '', () => reset(get().name)) : A.icon('pf-turn-left', A.T('adm_back_config'), () => reset(get().name)) }]; s = null; },
    items: () => s ? RULES.map(([name, icon, text]) => ({ name, icon, text })) : [],
    id: x => x.name,
    cell: x => ({ title: A.T(x.text), icon: x.icon }),
    load,
  });

  const clean = c => {
    const out = { key: c.key, cam: c.cam, keep: !!c.keep, off: !!c.off };
    if (c.label && c.label !== A.T('cat_' + c.key)) out.label = c.label;
    return out;
  };
  const setCats = next => A.change({ key: 'categories', from: s.categories, to: next, show: v => { s.categories = v; paint(); }, call: () => A.call('setSetting', 'categories', next.map(clean)) }).then(r => { if (r.ok) A.learn(); });
  const change = (key, fields) => setCats(s.categories.map(c => c.key === key ? { ...c, ...fields } : c));
  function move(key, by) {
    const next = s.categories.slice(), i = next.findIndex(c => c.key === key);
    if (i < 0 || !next[i + by]) return;
    [next[i], next[i + by]] = [next[i + by], next[i]];
    setCats(next);
  }
  A.screen('categories', {
    icon: 'pf-grid', title: 'adm_s_categories', kinds: ['setting'], detail: null,
    built() {
      this.cols = [
        { label: A.T('adm_name'), width: '9rem', make: get => { const f = A.input({ kind: 'text', max: 40, onSave: v => change(get().key, { label: v || A.T('cat_' + get().key) }) }); f.sync = c => { const n = A.T('cat_' + c.key); f.hint(n); f.set(c.label === n ? null : c.label); }; return f; } },
        { label: A.T('adm_camera'), width: '7.5rem', make: get => { const c = get(), list = CAMS.map(([v, k]) => [v, A.T(k)]); if (c.cam && !CAMS.some(x => x[0] === c.cam)) list.push([c.cam, c.cam]); const d = A.dropdown(list, c.cam, v => change(get().key, { cam: v })); d.sync = x => d.set(x.cam); return d; } },
        { label: A.T('adm_in_menus'), width: '4.75rem', make: get => { const c = A.check('', true, v => change(get().key, { off: !v })); c.sync = x => c.set(!x.off); return c; } },
        { label: A.T('adm_keep'), width: '5rem', make: get => { const c = A.check('', false, v => change(get().key, { keep: v })); c.sync = x => c.set(x.keep); return c; } },
        { label: '', width: '5rem', make: get => { const b = A.el('div', 'acts2'), up = A.icon('pf-up', A.T('adm_up'), () => move(get().key, -1)), down = A.icon('pf-down', A.T('adm_down'), () => move(get().key, 1)); b.append(up, down); b.sync = x => { const i = s.categories.indexOf(x); up.disabled = i === 0; down.disabled = i === s.categories.length - 1; }; return b; } },
      ];
    },
    items: () => s ? s.categories : [],
    id: c => c.key,
    cell: c => ({ title: c.label || A.T('cat_' + c.key), icon: 'pf-' + c.key, off: c.off }),
    actions: () => [A.btn(A.T('adm_back_config'), '', () => reset('categories'))],
    load,
  });

  async function load() {
    const mine = ++round, r = await A.call('getSettings');
    if (mine !== round) return;
    if (!r.ok) { A.toast(A.why(r.why), true); return; }
    s = r.data;
    s.categories = A.list(s.categories);
    paint();
  }
})();
