import vm from 'node:vm';
import fs from 'node:fs';
import { join, basename, dirname } from 'node:path';
import assert from 'node:assert/strict';

const [ui, root] = process.argv.slice(2);
const FASTER = 10;
const sleep = ms => new Promise(r => setTimeout(r, ms));
const put = (f, t) => { fs.mkdirSync(dirname(f), { recursive: true }); fs.writeFileSync(f, typeof t === 'string' ? t : JSON.stringify(t)); };
const read = f => { try { return fs.readFileSync(f, 'utf8'); } catch { return null; } };
const json = f => JSON.parse(read(f));
const list = d => { try { return fs.readdirSync(d).sort(); } catch { return []; } };
const MOVED = { first: false, moves: [{ g: 'm', slot: 11, from: ['a', 1], to: ['a', 2] }], slotMoves: [], replaced: [], emptied: [], missing: [], added: 0, shifted: 0, migration: null, index: null };
const SAME = { ...MOVED, moves: [] };

function node() {
  const st = { style: { setProperty() { } }, classList: { toggle() { }, add() { }, remove() { }, contains: () => false }, dataset: {}, childNodes: [], hidden: false, textContent: '', innerHTML: '', value: '' };
  return new Proxy(function () { }, {
    get(_, k) {
      if (k in st) return st[k];
      if (k === 'then') return undefined;
      if (k === Symbol.toPrimitive) return () => '';
      if (k === 'firstChild' || k === 'lastChild') return st[k] = node();
      if (k === 'querySelectorAll' || k === 'getAnimations') return () => [];
      if (k === 'getBoundingClientRect') return () => ({ left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 });
      if (/^offset/.test(String(k))) return 0;
      if (k === 'appendChild') return x => { st.childNodes.push(x); return x; };
      return () => node();
    },
    set(_, k, v) { st[k] = v; return true; },
  });
}

function shell(dir, opts, send) {
  const data = join(dir, 'appdata'), projects = join(data, 'projects');
  let running = null;
  const event = (kind, d) => send('onEvent', { kind, data: d });
  const lookFor = p => { if (opts.locked === p) throw new Error(`${p}: in use`); return read(p); };
  const keepBad = p => { fs.renameSync(p, p + '.bad'); return basename(p) + '.bad'; };
  const at = a => join(a.server, 'resources', a.folder);
  const cmds = {
    getEnv: () => ({ version: '0', dataDir: data, engine: join(dir, 'purefx-engine.exe'), cores: 8, missing: [], data: { posesM: 'pm', posesF: 'pf', wardrobe: join(dir, 'wardrobe'), ymtTemplate: 'ymt', glovesM: 'gl', pipeline: 'pl', forced: 'fo' } }),
    loadSettings(a) {
      const name = a.name || (read(join(data, 'current.txt')) || 'Default').trim(), file = join(projects, name + '.json'), t = read(file);
      try { return { name, settings: JSON.parse(t), bad: null }; } catch { return { name, settings: null, bad: keepBad(file) }; }
    },
    saveSettings(a) { const f = join(projects, a.name + '.json'); fs.rmSync(f, { force: true }); put(f, a.settings); put(join(data, 'current.txt'), a.name); },
    listProjects: () => list(projects).filter(f => f.endsWith('.json')).map(f => f.slice(0, -5)),
    deleteProject: a => fs.rmSync(join(projects, a.name + '.json'), { force: true }),
    readText: a => lookFor(a.path),
    writeText: a => put(a.path, a.text),
    keepBad: a => keepBad(a.path),
    removeFile(a) { const had = fs.existsSync(a.path); fs.rmSync(a.path, { force: true }); return had; },
    exists: a => a.paths.map(p => !!p && fs.existsSync(p)),
    listDir: a => list(a.path).map(name => ({ name, dir: fs.statSync(join(a.path, name)).isDirectory(), size: 0 })),
    copy(a) { if (opts.diskFull) throw new Error('disk full'); fs.mkdirSync(dirname(a.to), { recursive: true }); fs.cpSync(a.from, a.to, { recursive: true }); return 1; },
    clearStream(a) { fs.rmSync(join(at(a), a.name, 'stream'), { recursive: true, force: true }); return true; },
    clearParts(a) { const old = list(at(a)).filter(n => /_part\d+$/.test(n) && a.names.includes(n.replace(/_part\d+$/, '')) && !a.names.includes(n)); for (const n of old) fs.rmSync(join(at(a), n), { recursive: true }); return old; },
    pickFolder: () => opts.pick,
    cancelJob() { if (running) running(1); },
    updateCheck: () => ({ installed: true, current: '1', latest: null }),
    updateDownload: () => sleep(20).then(() => ({ version: '9' })),
    updateApply() { opts.applied = true; },
    sysCheck: () => ({ ok: true }), busyCheck: () => ({}), keepAwake() { },
    runEngine(a) {
      if (running) throw new Error('Another job is still running. Wait for it or cancel it first.');
      const cfg = a.config && JSON.parse(a.config.text);
      if (a.config) put(a.config.path, a.config.text);
      opts.jobs.push({ name: a.name, args: a.args, cfg });
      const end = running = code => { if (running !== end) return; running = null; setTimeout(() => event('done', { name: a.name, code }), 1); };
      sleep(1).then(() => opts.engine(a, cfg, text => event('line', { text }), () => running !== end)).then(code => end(code || 0));
    },
  };
  return async m => {
    if (opts.slow) await sleep(opts.slow);
    try { send('onReply', { id: m.id, ok: true, data: (await cmds[m.cmd](m.args)) ?? null }); } catch (e) { send('onReply', { id: m.id, ok: false, data: e.message }); }
  };
}

function engine(o) {
  return async (a, cfg, line, stopped) => {
    if (a.args[0] === 'layoutdiff') put(join(cfg.out, 'layout_diff.json'), o.diff ? o.diff(cfg) : SAME);
    if (a.args[0] === 'apply') {
      for (const p of cfg.packs) { fs.rmSync(join(cfg.out, basename(p)), { recursive: true, force: true }); fs.cpSync(p, join(cfg.out, basename(p)), { recursive: true }); }
      put(join(cfg.out, 'layout.json'), { resources: cfg.packs.map(p => basename(p)) });
      put(join(cfg.out, 'apply_report.json'), { skipped: [] });
    }
    return o.on ? o.on(a, line, stopped) : 0;
  };
}

function open(name, projects, o = {}) {
  const dir = join(root, name), nodes = [], byId = {};
  put(join(dir, 'purefx-engine.exe'), ''); put(join(dir, 'gta', 'GTA5.exe'), '');
  const pack = n => { put(join(dir, n, 'fxmanifest.lua'), n); return join(dir, n); };
  const base = (out, packs) => ({ gta: join(dir, 'gta'), packs: packs.map(pack), output: join(dir, out), setupDone: true });
  const made = projects({ dir, base });
  for (const [n, s] of Object.entries(made)) put(join(dir, 'appdata', 'projects', n + '.json'), s);
  put(join(dir, 'appdata', 'current.txt'), Object.keys(made)[0]);
  const opts = { jobs: [], slow: o.slow, engine: engine(o) };
  const create = () => { const n = node(); nodes.push(n); return n; };
  const w = {
    console, performance, URL, setTimeout: (f, ms, ...a) => setTimeout(f, (ms || 0) / FASTER, ...a), clearTimeout, setInterval: () => 0, clearInterval() { }, requestAnimationFrame() { },
    matchMedia: () => ({ matches: true }), innerWidth: 1000, innerHeight: 800, CSS: { escape: s => s }, getComputedStyle: () => ({ fontSize: '16px' }), navigator: {}, location: { origin: 'http://x' }, addEventListener() { },
    document: { getElementById: i => byId[i] || (byId[i] = node()), createElement: create, createTextNode: node, querySelector: () => null, querySelectorAll: () => [], addEventListener() { }, removeEventListener() { }, body: node(), documentElement: node(), activeElement: { tagName: '' } },
  };
  const answer = shell(dir, opts, (to, m) => w.armfit[to](m));
  w.window = w; w.ipc = { postMessage: s => { answer(JSON.parse(s)); } };
  vm.createContext(w);
  const run = c => vm.runInContext(c, w);
  for (const f of ['compare.js', 'library.js', 'app.js']) run(fs.readFileSync(join(ui, f), 'utf8').replace(/^'use strict';/, '').replace(/^start\(\)\.catch.*$/m, ''));
  run(`var BUTTONS = {}, LISTS = [], TOASTS = [];
    { const b = btn, d = dropdown; btn = (...a) => { BUTTONS[a[0]] = a[2]; return b(...a); }; dropdown = (...a) => { LISTS.push(a); return d(...a); }; }
    render = async () => {}; rail = railStates = glideAll = updateBadge = redrawGrid = drawPanel = afterEdit = openGuide = dock = () => {};
    toast = m => { TOASTS.push(m); }; go = k => { page = k; };`);
  const page = {
    dir, opts, run, nodes, at: (...p) => join(dir, ...p), names: () => opts.jobs.map(j => j.name), status: s => JSON.parse(run(`JSON.stringify(S.status[${JSON.stringify(s)}] || null)`)),
    settle: () => sleep(60),
    async press(label) { run('BUTTONS = {}'); await run('exportResult(document.createElement("div"))'); assert.ok(run('BUTTONS')[label], `no button ${label}`); await run('BUTTONS')[label](); await sleep(20); await run(`(async () => { while (RUN.going ?? job) await new Promise(r => setTimeout(r, 10)); })()`); },
    async project() { nodes.length = 0; run('LISTS = []; BUTTONS = {}'); await run('RENDER.project(document.createElement("div"))'); },
    async pick(name) { await page.project(); await run('LISTS').find(l => l[1] === null && l[3] === run('NAME'))[2](name); },
    async rename(name) { await page.project(); const i = nodes.find(n => n.onchange && n.value === run('NAME')); i.value = name; await i.onchange(); },
    async newProject() { await page.project(); await run('BUTTONS')['New project'](); await page.settle(); },
    async output(folder) { await page.project(); opts.pick = folder; await nodes.filter(n => n.onclick && /<span>(Change|Choose folder)</.test(n.innerHTML))[1].onclick(); await page.settle(); },
    hide: i => run(`edit([L.pieces[${i}]], x => { x.hidden = true; }, null)`),
  };
  return run('(async () => { ENV = await call("getEnv"); await openProject(); })()').then(() => page);
}
const classify = (f, n) => put(f, { pieces: [{ key: 'm:base:11:0', fingerprint: 'g0', slot: 11, pack: 'game' }, ...Array.from({ length: n }, (_, i) => ({ key: `m:c1:11:${i}`, fingerprint: 'p' + i, slot: 11, pack: 'packA' }))] });
const one = (extra = {}) => ({ base }) => ({ A: { ...base('out', ['packA']), ...extra } });
const two = ({ base }) => ({ A: base('out', ['packA']), B: base('outB', ['packB']) });
const men = { genders: { m: true, f: false }, pictures: { on: false }, gloves: { on: false } };
const RES = ['server', 'resources', '[purefx]'];

const CASES = {
  async a_check_belongs_to_its_project() {
    const p = await open('check', two, { diff: cfg => cfg.new.includes('outB') ? SAME : MOVED });
    await p.run(`runSteps(['export'])`);
    assert.equal(p.run('exportCheck.needsYes'), true);
    await p.pick('B');
    assert.equal(p.run('exportCheck || lastExport'), null);
  },
  async a_run_keeps_its_project() {
    const p = await open('switch', two, { on: a => a.name === 'analyse' ? sleep(60) : 0 });
    const run = p.run(`runSteps(['analyse', 'optimise'])`);
    await sleep(20);
    await p.pick('B'); await p.newProject(); await p.output(p.at('outB'));
    assert.equal(p.run('NAME'), 'A');
    await run;
    assert.deepEqual([...new Set(p.opts.jobs.map(j => j.cfg.packs[0]))], [p.at('packA')]);
    assert.equal(p.run('S.output'), p.at('out'));
  },
  async a_rename_by_case_keeps_the_project() {
    const p = await open('rename', ({ base }) => ({ Server: base('out', ['packA']), Other: base('outB', ['packB']) }));
    await p.rename('server');
    assert.deepEqual(list(p.at('appdata', 'projects')), ['Other.json', 'server.json']);
    await p.rename('OTHER');
    assert.equal(p.run('NAME'), 'server');
    assert.equal(json(p.at('appdata', 'projects', 'Other.json')).output, p.at('outB'));
    await p.rename('Next');
    assert.deepEqual(list(p.at('appdata', 'projects')), ['Next.json', 'Other.json']);
  },
  async a_yes_counts_for_one_export() {
    const p = await open('yes', one(), { diff: () => MOVED });
    await p.run(`runSteps(['export'])`);
    p.opts.diskFull = true;
    await p.press('Export anyway');
    assert.match(p.status('export').err, /disk full/);
    p.opts.diskFull = false; p.opts.jobs.length = 0;
    await p.run(`runSteps(['export'])`);
    assert.deepEqual(p.names(), ['apply', 'check']);
    assert.equal(p.run('exportCheck.needsYes'), true);
  },
  async a_waiting_export_keeps_the_rest_of_the_run() {
    let n = 0;
    const p = await open('chunks', one({ ...men, fit: { on: true, chunkSize: 2 } }), { diff: () => n++ ? SAME : MOVED });
    classify(p.at('out', 'analyse', 'classify_m.json'), 6);
    const fits = () => p.names().filter(x => x === 'fit m').length;
    await p.run('runAll()');
    assert.equal(fits(), 1);
    assert.equal(json(p.at('out', '_jobs', 'run.json')).done.at(-1), 'fit@0');
    await p.press('Export anyway');
    assert.equal(fits(), 4);
    assert.equal(p.names().filter(x => x === 'apply').length, 4);
    assert.equal(read(p.at('out', '_jobs', 'chunks.json')), null);
    assert.equal(p.run('RUN.steps'), null);
  },
  async a_cancelled_export_is_checked_again_by_continue() {
    const p = await open('cancel', one(), { diff: () => MOVED });
    await p.run(`runSteps(['optimise', 'export'])`);
    await p.press('Cancel');
    p.opts.jobs.length = 0;
    await p.run('continueRun()');
    assert.deepEqual(p.names(), ['apply', 'check']);
    assert.equal(p.run('exportCheck.needsYes'), true);
  },
  async unreadable_settings_are_kept() {
    const p = await open('settings', () => ({ Server: '{"gta":"x","packs":["a"' }));
    await p.run('(save(), 0)'); await p.settle();
    assert.equal(read(p.at('appdata', 'projects', 'Server.json.bad')), '{"gta":"x","packs":["a"');
    assert.match(p.run('TOASTS').join(), /settings of Server could not be read/);
  },
  async unreadable_library_is_kept() {
    const p = await open('library', one());
    classify(p.at('out', 'analyse', 'classify_m.json'), 2);
    put(p.at('out', 'library.json'), '{"version":1,"pieces":{"p1":{');
    await p.run('LIB.reload()'); p.hide(1); await p.settle();
    assert.equal(read(p.at('out', 'library.json.bad')), '{"version":1,"pieces":{"p1":{');
    assert.deepEqual(Object.keys(json(p.at('out', 'library.json')).pieces), ['p0']);
    assert.match(p.run('TOASTS').join(), /Library changes could not be read/);
  },
  async a_library_in_use_is_not_written_over() {
    const p = await open('locked', one()), mine = { version: 1, pieces: { p1: { key: 'm:c1:11:1', label: 'mine' } } };
    classify(p.at('out', 'analyse', 'classify_m.json'), 2);
    put(p.at('out', 'library.json'), mine);
    p.opts.locked = p.at('out', 'library.json');
    await p.run('LIB.reload()'); p.hide(1); await p.settle();
    assert.deepEqual(json(p.at('out', 'library.json')), mine);
    assert.match(p.run('L.unread'), /not saved/);
  },
  async another_output_folder_is_read_first() {
    const p = await open('output', one()), theirs = { version: 1, pieces: { zz: { key: 'm:q:11:0', label: 'theirs' } } };
    for (const o of ['out', 'other']) classify(p.at(o, 'analyse', 'classify_m.json'), 2);
    put(p.at('other', 'library.json'), theirs); put(p.at('out', '_jobs', 'run.json'), { steps: ['analyse', 'fit'], done: ['analyse'] });
    await p.run('LIB.reload()'); await p.run('loadRun()');
    p.run('exportCheck = { needsYes: true }');
    p.hide(1);
    await p.output(p.at('other'));
    assert.deepEqual(Object.keys(json(p.at('out', 'library.json')).pieces), ['p0']);
    p.hide(2); await p.settle();
    assert.deepEqual(Object.keys(json(p.at('other', 'library.json')).pieces).sort(), ['p1', 'zz']);
    assert.equal(p.run('RUN.steps || exportCheck'), null);
  },
  async a_new_project_starts_empty() {
    const p = await open('new', one());
    put(p.at('out', '_jobs', 'run.json'), { steps: ['analyse', 'fit@1'], done: ['analyse'] });
    put(p.at('out', '_jobs', 'chunks.json'), { chunks: [['m:base:11:0'], ['m:c1:11:0']], fitted: 0 });
    await p.run('loadRun()');
    assert.equal(p.run('waitingTops().length'), 1);
    p.run('exportCheck = { needsYes: true }; set("load", 0.4)');
    await p.newProject();
    assert.equal(p.run('NAME'), 'Project 2');
    assert.equal(p.run('RUN.steps || exportCheck || waitingTops().length'), 0);
    assert.equal(json(p.at('appdata', 'projects', 'A.json')).load, 0.4);
  },
  async stopped_pictures_keep_the_old_list() {
    const p = await open('pictures', one(), {
      async on(a, line, stopped) {
        if (a.name === 'pictures m') put(p.at('out', 'pictures', 'pictures.json'), [{ gender: 'm' }]);
        if (a.name === 'pictures f') { p.run('stopRun()'); while (!stopped()) await sleep(2); }
      },
    });
    put(p.at('out', 'pictures', 'pictures_f.json'), [{ gender: 'f' }]);
    await p.run(`runSteps(['pictures'])`);
    assert.deepEqual(json(p.at('out', 'pictures', 'pictures_f.json')), [{ gender: 'f' }]);
    assert.deepEqual(json(p.at('out', 'pictures', 'pictures_m.json')), [{ gender: 'm' }]);
  },
  async gloves_get_pictures_and_reach_the_menu() {
    const p = await open('glovepics', one({ genders: { m: true, f: false } }), {
      on: a => { if (a.name === 'glove pictures m') put(p.at('out', 'pictures', 'glove_pictures_m.json'), [{ file: 'm/purefx_shirts_m1/decl_000_a.webp' }]); },
    });
    await p.run(`runSteps(['pictures'])`);
    assert.ok(!p.names().includes('glove pictures m'));
    put(p.at('out', 'gloves', 'purefx_shirts', 'fxmanifest.lua'), '');
    put(p.at('out', 'pictures', 'm', 'x.webp'), ''); put(p.at('wardrobe', 'fxmanifest.lua'), '');
    await p.run(`runSteps(['pictures'])`);
    assert.ok(p.names().includes('glove pictures m'));
    const job = json(p.at('out', '_jobs', 'glove_pictures_m.json'));
    assert.equal(job.gloves, true); assert.equal(job.vanilla, false); assert.equal(job.packs.length, 1); assert.match(job.packs[0], /purefx_shirts$/);
    await p.run(`runSteps(['export'])`);
    const index = fs.readdirSync(p.at('out'), { recursive: true }).find(f => /html[\\/]pics[\\/]index\.json$/.test(f));
    assert.ok(json(p.at('out', index)).includes('m/purefx_shirts_m1/decl_000_a.webp'));
  },
  async only_these_tops_fits_only_their_gender() {
    const p = await open('only', one({ fit: { only: 'm:base:4' } }));
    await p.run(`runSteps(['fit'])`);
    assert.deepEqual(p.opts.jobs.filter(j => /^fit/.test(j.name)).map(j => [j.name, ...j.args.slice(2)]), [['fit m', '--only', 'm:base:4']]);
    p.run('S.fit.only = "base:4"');
    await p.run(`runSteps(['fit'])`);
    assert.match(p.status('fit').err, /Only these tops/);
  },
  async a_womens_project_gets_gloves() {
    const p = await open('women', one({ genders: { m: false, f: true }, fit: { on: true, chunks: false }, pictures: { on: false } }));
    await p.run(`runSteps(['gloves'])`);
    assert.match(p.status('gloves').err, /women's shirts/);
    put(p.at('out', 'fit', 'out_f', 'purefx_shirts_f', 'fxmanifest.lua'), '');
    put(p.at('out', 'gamedata', 'rock', 'female', 'mp_f', 'uppr_000_r.ydd'), '');
    p.opts.jobs.length = 0;
    await p.run('runAll()');
    assert.deepEqual(p.names().filter(n => /glove/.test(n)), ['women\'s glove list', 'gloves f']);
    assert.equal(p.status('gloves').ok, true);
  },
  async a_failed_piece_list_fails_analyse() {
    let code = 134;
    const p = await open('classify', one({ ...men, fit: { on: true, chunkSize: 2 } }), { on: a => a.name === 'classify' ? code : 0 });
    await p.run('runAll()');
    assert.equal(p.status('analyse').ok, false);
    assert.equal(p.status('fit'), null);
    code = 2;
    await p.run(`runSteps(['analyse'])`);
    assert.equal(p.status('analyse').ok, true);
  },
  async failed_menu_pictures_fail_the_export() {
    const p = await open('thumbs', one(), { on: a => a.args[0] === 'thumbs' ? 134 : 0 });
    put(p.at('wardrobe', 'fxmanifest.lua'), ''); put(p.at('out', 'pictures', 'm', 'x.webp'), ''); put(p.at('out', 'pictures', 'pictures_m.json'), [{ file: 'm/x.webp' }]);
    await p.run(`runSteps(['export'])`);
    assert.match(p.status('export').err, /menu pictures/);
    assert.equal(read(p.at('out', 'layout.json')), null);
  },
  async glove_notes_survive_a_long_log() {
    const p = await open('notes', one({ genders: { m: true, f: false } }), { on: (a, line) => { if (a.args[0] === 'glovelayer') { line('design skipped: m:12: costume hand'); line('design skipped: m:13: no cloth'); } } });
    put(p.at('out', 'fit', 'out_m', 'purefx_shirts', 'fxmanifest.lua'), '');
    p.run(`for (let i = 0; i < 4000; i++) log('fit line')`);
    await p.run(`runSteps(['gloves'])`);
    assert.deepEqual(json(p.at('out', 'gloves', 'flags.json')).map(f => f.key), ['m:12', 'm:13']);
  },
  async every_pack_is_exported_or_named() {
    const p = await open('manifest', one());
    put(p.at('older', '__resource.lua'), ''); put(p.at('[clothes]', 'kit', 'fxmanifest.lua'), '');
    p.run(`S.packs.push(${JSON.stringify(p.at('older'))})`);
    await p.run(`runSteps(['export'])`);
    assert.deepEqual(list(p.at('out', ...RES)), ['older', 'packA']);
    p.run(`S.packs.push(${JSON.stringify(p.at('[clothes]'))})`);
    await p.run(`runSteps(['export'])`);
    assert.match(p.status('export').err, /\[clothes\]/);
  },
  async an_export_leaves_no_old_models() {
    const p = await open('stream', one());
    put(p.at('packA', 'stream', 'x.ydd'), '1'); put(p.at('packA_part2', 'stream', 'z.ydd'), '1'); put(p.at('packA_part2', 'fxmanifest.lua'), '');
    p.run(`S.packs.push(${JSON.stringify(p.at('packA_part2'))})`);
    await p.run(`runSteps(['export'])`);
    put(p.at('out', ...RES, 'mine', 'stream', 'own.ydd'), '1');
    fs.rmSync(p.at('packA', 'stream', 'x.ydd')); put(p.at('packA', 'stream', 'z.ydd'), '2');
    p.run('S.packs.pop()');
    await p.run(`runSteps(['export'])`);
    assert.deepEqual(list(p.at('out', ...RES)), ['mine', 'packA']);
    assert.deepEqual(list(p.at('out', ...RES, 'packA', 'stream')), ['z.ydd']);
    assert.deepEqual(list(p.at('out', ...RES, 'mine', 'stream')), ['own.ydd']);
  },
  async a_network_folder_keeps_its_two_backslashes() {
    const p = await open('network', one());
    assert.equal(p.run(String.raw`join('\\\\nas\\share\\', 'a//b', '', 'c')`), String.raw`\\nas\share\a\b\c`);
    assert.equal(p.run(String.raw`join('out\\sub\\\\', 'a')`), String.raw`out\sub\a`);
  },
  async an_update_waits_for_a_run_started_meanwhile() {
    const p = await open('update', one(), { on: () => sleep(80) });
    p.run('UPD.latest = "9"');
    const update = p.run('installUpdate()'), run = p.run(`runSteps(['analyse'])`);
    await update; assert.equal(p.opts.applied, undefined);
    await run; await p.run('installUpdate()');
    assert.equal(p.opts.applied, true);
  },
  async two_clicks_start_one_run() {
    const p = await open('double', one(), { slow: 2, on: () => sleep(20) });
    const ended = await Promise.race([Promise.all([p.run(`runSteps(['analyse'])`), p.run(`runSteps(['analyse'])`)]), sleep(1500)]);
    assert.deepEqual(ended && [...ended], [true, undefined]);
    assert.deepEqual(p.names(), ['analyse', 'classify']);
  },
  async a_left_over_pause_is_taken_away() {
    const p = await open('pause', two);
    put(p.at('outB', '_jobs', 'pause'), '');
    await p.pick('B');
    assert.equal(read(p.at('outB', '_jobs', 'pause')), null);
  },
};

const out = {};
for (const [name, check] of Object.entries(CASES)) {
  try { await Promise.race([check(), sleep(10000).then(() => { throw new Error('did not end'); })]); out[name] = null; } catch (e) { out[name] = e.stack.split('\n').slice(0, 12).join('\n'); }
}
console.log(JSON.stringify(out));
process.exit(0);
