const FIGURE = (() => {
  const TALL = 1.92, MIDDLE = -0.06, FOV = 40;
  const ORDER = ['base', 'feet', 'shorts', 'shoes', 'legs', 'bare', 'tops', 'watches', 'bracelets', 'vests', 'chains', 'bags', 'masks', 'glasses', 'hats'];
  const PRESET = { full: [2.6, 0], face: [0.9, 0.62], torso: [1.6, 0.25], hands: [1.3, 0], legs: [1.8, -0.45], feet: [1.2, -0.85] };
  const clamp = (a, v, b) => Math.max(a, Math.min(b, v)), share = v => v * 100 + '%';
  const seen = dist => 2 * dist * Math.tan(FOV * Math.PI / 360);
  const el = document.getElementById('ped'), made = new Map();
  const cam = { dist: 2.6, height: 0, tx: 0.5 };
  let want = {}, turn = 0;

  function image(cat, id) {
    if (made.has(id)) return made.get(id);
    const at = PED.layers[id];
    if (!at) return null;
    const m = new Image();
    m.alt = '';
    m.draggable = false;
    m.hidden = true;
    m.src = `ped/${id}.webp`;
    m.style.cssText = `left:${share(at[0])};top:${share(at[1])};width:${share(at[2])};height:${share(at[3])};z-index:${ORDER.indexOf(cat)}`;
    el.appendChild(m);
    made.set(id, m);
    return m;
  }
  async function show() {
    const mine = ++turn, on = new Set([image('base', 'base')]);
    if (!want.shoes) on.add(image('feet', 'feet'));
    if (!want.tops) on.add(image('bare', 'bare'));
    for (const cat in want) on.add(image(cat, want[cat]));
    on.delete(null);
    await Promise.all([...on].map(m => m.decode().catch(() => {})));
    if (mine !== turn) return;
    for (const m of made.values()) m.hidden = !on.has(m);
  }
  function place(now) {
    const s = seen(cam.dist), r = parseFloat(getComputedStyle(document.documentElement).fontSize), stage = el.parentNode;
    const x = cam.tx * stage.clientWidth / r, y = (0.5 + (cam.height - MIDDLE) / s) * stage.clientHeight / r;
    el.classList.toggle('still', !!now);
    el.style.transform = `translate(${x}rem, ${y}rem) scale(${TALL / s}) translate(-50%, -50%)`;
    if (now) void el.offsetWidth;
  }
  addEventListener('resize', () => place(true));
  el.style.aspectRatio = PED.ratio;
  return {
    has: id => id in PED.layers,
    show(on) { el.hidden = !on; },
    wear(look) { want = look; show(); },
    camera(d) {
      if (d.stand) {
        const s = TALL / clamp(0.1, d.stand.h, 1.5);
        Object.assign(cam, { tx: d.stand.x, dist: s / seen(1), height: MIDDLE + (d.stand.y - 0.5) * s });
      } else if (d.preset) {
        const [dist, height] = PRESET[d.preset] || PRESET.full;
        Object.assign(cam, { dist, height, tx: d.tx == null ? 0.5 : d.tx });
      }
      if (d.zoom) cam.dist = clamp(0.5, cam.dist + d.zoom, 4);
      if (d.dy) cam.height = clamp(-1, cam.height + d.dy * 0.002, 1);
      place(!!(d.stand && d.stand.now));
    },
    point: up => 0.5 + (cam.height - up) / seen(cam.dist),
    metre: () => 1 / seen(cam.dist),
    x: () => cam.tx,
  };
})();
