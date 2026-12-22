import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { spawn } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { join, extname, normalize } from 'node:path';

const [resource, browser, profile] = process.argv.slice(2);
const sleep = ms => new Promise(r => setTimeout(r, ms));
let calls = 0;

const CONNECT_STUB = `window.PFXConnect = (base, doing) => { window.DOING = doing; window.STATES = [];
  return { open: m => STATES.push(m), state: m => STATES.push(m), set() {}, say() {}, close() {}, shown: () => true }; };
window.PFXPost = async () => ({}); window.PFXKey = () => '';`;
const SYNC = `async () => { postMessage({ action: 'open', inventory: {}, slots: 10, maxweight: 1 }, '*'); await new Promise(r => setTimeout(r, 300));
  DOING('sync', {}); await new Promise(r => setTimeout(r, 1500)); return JSON.stringify(STATES[STATES.length - 1].me.items); }`;
const html = body => `<!doctype html><html><head><meta charset="utf-8"></head><body>${body}</body></html>`;
const framing = (relay, send) => html(`<script>
(async () => {
  const out = { hello: false, answers: [] };
  const f = document.createElement('iframe'); f.src = ${JSON.stringify(relay)}; document.body.appendChild(f);
  addEventListener('message', e => { if (e.source !== f.contentWindow) return; if (e.data && e.data.t === 'relay') out.hello = true; else out.answers.push(e.data); });
  await new Promise(r => f.onload = r); await new Promise(r => setTimeout(r, 300));
  const send = m => f.contentWindow.postMessage(m, '*');
  ${send}
  await new Promise(r => setTimeout(r, 1200));
  window.__r = out;
})();
</script>`);

const server = createServer(async (req, res) => {
  const host = (req.headers.host || '').split(':')[0], port = server.address().port, path = new URL(req.url, 'http://x').pathname;
  const own = `http://cfx-nui-purefx_wardrobe:${port}`, qb = `http://cfx-nui-qb-inventory:${port}`, other = `http://cfx-nui-other:${port}`;
  const relay = `${own}/html/inventory/relay.html`, connector = `<script src="${own}/html/inventory/connect-qb.js"></script>`;
  if (host === 'purefx_wardrobe') {
    res.setHeader('Access-Control-Allow-Origin', own);
    res.setHeader('Access-Control-Allow-Headers', 'Content-Type');
    if (req.method === 'OPTIONS') return res.end();
    if (path === '/packItems') { calls++; res.setHeader('Content-Type', 'application/json'); return res.end(JSON.stringify({ items: { 1: { name: 'REAL', slot: 1, amount: 1 } } })); }
  }
  if (host === 'cfx-nui-purefx_wardrobe') {
    if (path.endsWith('/connect.js')) { res.setHeader('Content-Type', 'text/javascript'); return res.end(CONNECT_STUB); }
    const file = normalize(join(resource, decodeURIComponent(path)));
    if (file.startsWith(normalize(resource)) && existsSync(file)) { res.setHeader('Content-Type', extname(file) === '.html' ? 'text/html' : 'text/javascript'); return res.end(await readFile(file)); }
  }
  res.setHeader('Content-Type', 'text/html');
  const valid = `send({ pfx: 1, t: 'items', id: 1 });`;
  const wrong = `send('items'); send(null); send({ t: 'items', id: 2 }); send({ pfx: 1, t: 'items', id: '3' }); send({ pfx: 1, t: 'other', id: 4 }); send({ pfx: 2, t: 'items', id: 5 });`;
  const spam = `setInterval(() => { for (let i = 1; i < 9; i++) parent.postMessage({ pfx: 1, t: 'items', id: i, items: { 1: { name: 'EVIL', slot: 1, amount: 1 } } }, '*'); }, 20);`;
  const routes = {
    [`${qb}/valid`]: () => framing(relay, valid),
    [`${qb}/wrong`]: () => framing(relay, wrong),
    [`${qb}/quiet`]: () => framing(relay, ''),
    [`${other}/framed`]: () => framing(relay, valid),
    [`${other}/around`]: () => html(`<iframe id="q" src="${qb}/quiet"></iframe><script>
      (async () => { const out = { answers: [] }; addEventListener('message', e => out.answers.push(e.data));
        await new Promise(r => q.onload = r); await new Promise(r => setTimeout(r, 800));
        q.contentWindow.frames[0].postMessage({ pfx: 1, t: 'items', id: 9 }, '*'); await new Promise(r => setTimeout(r, 1200)); window.__r = out; })();</script>`),
    [`${qb}/frame`]: () => html(`<iframe src="${relay}"></iframe>`),
    [`${qb}/outer`]: () => html(`<iframe id="q" src="/frame"></iframe><script>
      (async () => { const out = []; addEventListener('message', e => out.push(e.data)); await new Promise(r => setTimeout(r, 1500));
        q.contentWindow.frames[0].postMessage({ pfx: 1, t: 'items', id: 7 }, '*'); await new Promise(r => setTimeout(r, 1200)); window.__r = { answers: out }; })();</script>`),
    [`${qb}/plain`]: () => html(`${connector}<script>addEventListener('load', async () => { await new Promise(r => setTimeout(r, 1200)); window.__r = { items: await (${SYNC})() }; });</script>`),
    [`${qb}/sibling`]: () => html(`${connector}<iframe src="${other}/spam"></iframe><script>addEventListener('load', async () => { await new Promise(r => setTimeout(r, 1200)); window.__r = { items: await (${SYNC})() }; });</script>`),
    [`${other}/spam`]: () => html(`<script>${spam}</script>`),
    [`${qb}/real`]: () => html(`${connector}<script>addEventListener('message', async e => { if (e.data === 'GO') e.source.postMessage({ result: await (${SYNC})() }, '*'); });</script>`),
    [`${other}/fake`]: () => html(`<script>addEventListener('message', e => top.postMessage({ leak: e.data }, '*')); ${spam}</script>`),
    [`${other}/swap`]: () => html(`<iframe id="q" src="${qb}/real"></iframe><script>
      (async () => { const out = { leaks: [], result: null };
        addEventListener('message', e => { if (e.data && e.data.leak) out.leaks.push(e.data.leak); if (e.data && e.data.result) out.result = e.data.result; });
        await new Promise(r => setTimeout(r, 2000)); q.contentWindow.frames[0].location = '${other}/fake'; await new Promise(r => setTimeout(r, 1200));
        q.contentWindow.postMessage('GO', '*'); await new Promise(r => setTimeout(r, 2800)); window.__r = out; })();</script>`),
  };
  const page = routes[`http://${req.headers.host}${path}`];
  if (page) return res.end(page());
  res.statusCode = 404; res.end();
});
await new Promise(r => server.listen(0, '127.0.0.1', r));
const port = server.address().port;

const edge = spawn(browser, ['--headless=new', '--remote-debugging-port=0', `--user-data-dir=${profile}`, '--no-first-run', '--no-default-browser-check',
  '--disable-extensions', '--host-resolver-rules=MAP cfx-nui-* 127.0.0.1, MAP purefx_wardrobe 127.0.0.1', 'about:blank'], { stdio: 'ignore' });
const portFile = join(profile, 'DevToolsActivePort');
for (let i = 0; i < 100 && !existsSync(portFile); i++) await sleep(100);
await sleep(300);
const debug = readFileSync(portFile, 'utf8').split('\n')[0].trim();
const target = (await (await fetch(`http://127.0.0.1:${debug}/json/list`)).json()).find(p => p.type === 'page');
const ws = new WebSocket(target.webSocketDebuggerUrl);
await new Promise((r, j) => { ws.onopen = r; ws.onerror = j; });
let id = 0; const pending = new Map();
ws.onmessage = e => { const m = JSON.parse(e.data); if (m.id && pending.has(m.id)) { pending.get(m.id)(m.result); pending.delete(m.id); } };
const send = (method, params = {}) => new Promise(r => { pending.set(++id, r); ws.send(JSON.stringify({ id, method, params })); });

const out = {};
try {
  for (const [name, page] of [['valid', 'qb-inventory/valid'], ['wrong', 'qb-inventory/wrong'], ['framed', 'other/framed'], ['around', 'other/around'],
    ['notParent', 'qb-inventory/outer'], ['connector', 'qb-inventory/plain'], ['fakeAnswers', 'qb-inventory/sibling'], ['swapped', 'other/swap']]) {
    const before = calls;
    const [who, path] = page.split('/');
    await send('Page.navigate', { url: `http://cfx-nui-${who}:${port}/${path}` });
    let r = null;
    for (let i = 0; i < 100 && !r; i++) { await sleep(100); const x = await send('Runtime.evaluate', { expression: 'window.__r', returnByValue: true }); r = x && x.result && x.result.value; }
    out[name] = { ...r, calls: calls - before };
  }
} finally {
  const gone = new Promise(r => edge.once('exit', r));
  send('Browser.close');
  await Promise.race([gone, sleep(5000)]);
  ws.close(); edge.kill(); server.close();
}
console.log(JSON.stringify(out));
