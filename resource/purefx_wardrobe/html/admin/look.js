(() => {
  const HEIGHT = 0.86, WAIT = 60;
  let want = null, sent = '', timer = 0, whole = false, bar = null, drag = null, move = null;

  function zone() {
    const w = innerWidth, left = document.querySelector('.lay-window'), a = document.querySelector('.lay-left'), b = document.querySelector('.lay-right');
    if (left) return [0, left.getBoundingClientRect().left / w];
    if (a && b) return [a.getBoundingClientRect().right / w, b.getBoundingClientRect().left / w];
    return [0, 1];
  }
  function catOf(key) {
    const p = String(key).split(':');
    const c = A.cats.find(x => A.partOf(x) === p[2] && !x.gear && !x.gloves) || A.cats.find(x => A.partOf(x) === p[2]);
    return c && c.key;
  }
  function tell() {
    timer = 0;
    const [from, to] = zone(), x = (from + to) / 2;
    const list = !want ? [] : want.worn ? want.worn : [{ key: want.key, tex: want.tex || 0 }];
    const g = want ? want.g || String(want.key)[0] : null;
    const cat = !whole && want && want.key ? catOf(want.key) : null;
    const d = { g, bare: !!(want && want.worn), list, cam: cat ? { category: cat, tx: x } : { stand: { x, y: 0.5, h: HEIGHT } } };
    const sign = JSON.stringify(d);
    if (sign === sent) return;
    sent = sign;
    A.post('adminLook', d);
    if (bar) bar.style.left = x * 100 + 'vw';
  }
  A.preview = d => {
    want = d;
    if (!timer) timer = setTimeout(tell, WAIT);
  };
  A.lookBuilt = () => {
    sent = '';
    whole = false;
    bar = A.el('div', 'look');
    const turn = (icon, text, by) => {
      const b = A.icon(icon, A.T(text), () => {});
      b.onmousedown = () => { move = setInterval(() => A.post('adminCam', { turn: by }), 33); };
      return b;
    };
    const full = A.icon('pf-body', A.T('ui_cam_full'), () => { whole = !whole; full.classList.toggle('is-on', whole); sent = ''; tell(); });
    bar.append(turn('pf-turn-left', 'ui_turn_left', 4), full, turn('pf-turn-right', 'ui_turn_right', -4));
    A.$('stage').appendChild(bar);
  };
  A.lookAgain = () => { sent = ''; if (A.isOpen) A.preview(want); };
  const empty = t => t === document.body || t === document.documentElement || t.id === 'wd' || t.id === 'stage';
  document.addEventListener('mousedown', e => { if (A.isOpen && e.button === 0 && empty(e.target)) drag = { x: e.clientX, y: e.clientY, dx: 0, dy: 0, on: false }; });
  document.addEventListener('mousemove', e => {
    if (!drag) return;
    drag.dx += e.clientX - drag.x;
    drag.dy += e.clientY - drag.y;
    drag.x = e.clientX;
    drag.y = e.clientY;
    if (drag.on) return;
    drag.on = true;
    requestAnimationFrame(() => {
      if (!drag) return;
      A.post('adminCam', { dx: drag.dx, dy: drag.dy });
      drag.dx = drag.dy = 0;
      drag.on = false;
    });
  });
  document.addEventListener('mouseup', () => { drag = null; clearInterval(move); });
  document.addEventListener('wheel', e => { if (A.isOpen && empty(e.target)) A.post('adminCam', { zoom: e.deltaY > 0 ? 0.15 : -0.15 }); }, { passive: true });
})();
