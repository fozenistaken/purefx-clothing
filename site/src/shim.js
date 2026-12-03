(() => {
  let host = null;
  try {
    for (let w = window; !host; w = w.parent) {
      host = w.DEMO || null;
      if (w === w.parent) break;
    }
  } catch (e) { host = null; }
  const copy = v => v === undefined ? {} : JSON.parse(JSON.stringify(v));
  const ask = (res, name, data) => Promise.resolve(host ? host.answer(res, name, data) : {}).then(copy);
  const own = window.fetch.bind(window);
  window.fetch = (url, options) => {
    const m = /^https:\/\/(purefx_wardrobe|ox_inventory)\/(\w+)$/.exec(String(url));
    if (!m) return own(url, options);
    return ask(m[1], m[2], JSON.parse((options && options.body) || '{}')).then(r => ({ json: async () => r }));
  };
  window.PFX_LUA = (name, data) => ask('purefx_wardrobe', name, copy(data));
  const kept = host ? host.kept : new Map();
  Object.defineProperty(window, 'localStorage', { value: {
    getItem: k => kept.has(k) ? kept.get(k) : null,
    setItem: (k, v) => { kept.set(k, String(v)); },
    removeItem: k => { kept.delete(k); },
  } });
})();
