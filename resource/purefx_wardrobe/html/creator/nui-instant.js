// nui-instant.js: actions answer at once. Copy into a NUI page (or import the parts) and use instead of
// "set busy, await, rebuild". Verified 2026-11-18 in pure-whip-police's station panels (lockers, armory, wardrobe).
//
//   const ui = NuiInstant({ post: (body) => fetchNui('act', body), render, gapMs: 160 });
//   ui.act('move', args, { shown: true, apply: (data) => ..., failed: () => ui.act('read', {}, ...) });
//   ui.morph(root, html);   // in render(), instead of root.innerHTML = html after the first draw

(() => {
  const RUNTIME_CLASSES = ['gone', 'enter', 'leave', 'kf', 'drag'];
  const kept = (n) => n.nodeType === 1 && (n.classList.contains('pwp-glider') || n.hasAttribute('data-persist'));
  const sameKind = (a, b) => a.nodeType === b.nodeType && a.nodeName === b.nodeName
    && (a.nodeType !== 1 || (a.getAttribute('data-key') || '') === (b.getAttribute('data-key') || ''));

  const morphAttrs = (o, n) => {
    const fellBack = o.tagName === 'IMG' && o.dataset.orig && o.dataset.orig === n.getAttribute('src');
    for (const at of [...o.attributes]) {
      if (at.name === 'class' || at.name === 'style' || n.hasAttribute(at.name)) continue;
      if (fellBack && at.name === 'data-orig') continue;
      o.removeAttribute(at.name);
    }
    for (const at of [...n.attributes]) {
      if (at.name === 'class') continue;
      if (fellBack && (at.name === 'src' || at.name === 'data-alt')) continue;
      if (o.getAttribute(at.name) !== at.value) o.setAttribute(at.name, at.value);
    }
    const runtime = RUNTIME_CLASSES.filter((c) => o.classList.contains(c));
    const cls = [n.getAttribute('class') || '', ...runtime].join(' ').trim();
    if ((o.getAttribute('class') || '') !== cls) { if (cls) o.setAttribute('class', cls); else o.removeAttribute('class'); }
    if ((o.tagName === 'INPUT' || o.tagName === 'TEXTAREA') && document.activeElement !== o && o.value !== n.value) o.value = n.value;
  };

  const morphKids = (o, n) => {
    const old = [...o.childNodes].filter((c) => !kept(c));
    const want = [...n.childNodes];
    want.forEach((w, i) => {
      const c = old[i];
      if (!c) o.appendChild(w);
      else if (!sameKind(c, w)) o.replaceChild(w, c);
      else if (c.nodeType === 1) { morphAttrs(c, w); if (c.tagName !== 'TEXTAREA' || document.activeElement !== c) morphKids(c, w); }
      else if (c.nodeValue !== w.nodeValue) c.nodeValue = w.nodeValue;
    });
    for (let i = want.length; i < old.length; i++) old[i].remove();
  };

  const morph = (el, html) => {
    const t = document.createElement('template');
    t.innerHTML = html;
    morphKids(el, t.content);
  };

  function NuiInstant({ post, render, busyMs = 300, gapMs = 0 }) {
    const state = { busy: false, inflight: {}, err: null };
    let queue = Promise.resolve();
    let waiting = 0;
    let timer = 0;
    let lastSent = 0;

    const paced = (body) => new Promise((done) => {
      const wait = Math.max(0, lastSent + gapMs - performance.now());
      setTimeout(() => { lastSent = performance.now(); done(post(body)); }, wait);
    });

    const act = (action, args, { shown = false, apply, failed, keepErr = false } = {}) => {
      if (!shown) waiting += 1;
      if (!keepErr) state.err = null;
      state.inflight[action] = (state.inflight[action] || 0) + 1;
      if (!shown && !timer) timer = setTimeout(() => { timer = 0; if (waiting) { state.busy = true; render(); } }, busyMs);
      queue = queue.then(() => paced({ action, args })).then((r) => {
        if (!shown) waiting -= 1;
        state.inflight[action] -= 1;
        if (!r || !r.ok) { state.err = (r && r.why) || 'Something went wrong'; if (failed) failed(r); }
        else if (apply) apply(r.data, state.inflight[action]);
        if (!waiting) { clearTimeout(timer); timer = 0; state.busy = false; }
        render();
      });
      return queue;
    };

    return { state, act, morph };
  }

  window.NuiInstant = NuiInstant;
  window.NuiInstant.morph = morph;
})();
