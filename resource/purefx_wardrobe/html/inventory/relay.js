(() => {
  const port = location.port ? ':' + location.port : '';
  const FROM = `${location.protocol}//cfx-nui-qb-inventory${port}`;
  const OWN = location.hostname.replace(/^cfx-nui-/, '');
  if (window.parent === window || location.ancestorOrigins[0] !== FROM) return;
  const reply = m => window.parent.postMessage(m, FROM);
  addEventListener('message', async e => {
    if (e.source !== window.parent || e.origin !== FROM) return;
    const m = e.data;
    if (!m || typeof m !== 'object' || m.pfx !== 1 || m.t !== 'items' || !Number.isInteger(m.id)) return;
    let items = null;
    try {
      const r = await fetch(`${location.protocol}//${OWN}${port}/packItems`, { method: 'POST', headers: { 'Content-Type': 'application/json; charset=UTF-8' }, body: '{}' });
      const d = await r.json();
      if (d && typeof d.items === 'object') items = d.items;
    } catch (err) { console.error('[purefx]', err); }
    reply({ pfx: 1, t: 'items', id: m.id, items });
  });
  reply({ pfx: 1, t: 'relay' });
})();
