(() => {
  const drawn = window.samplePieces, figure = window.figure;
  addEventListener('DOMContentLoaded', () => {
    const own = window.call;
    window.call = (cmd, args) => {
      if (cmd !== 'openUrl') return own(cmd, args);
      window.open(args.url, '_blank', 'noopener');
      return Promise.resolve(null);
    };
  });

  const CAT = { 11: 'tops', 8: 'under', 4: 'legs', 6: 'shoes', 1: 'masks', p0: 'hats', 9: 'vests', 5: 'bags', p1: 'glasses', 7: 'chains', p6: 'watches' };
  const PREFIX = { tops: 'jbib', under: 'accs', legs: 'lowr', shoes: 'feet', masks: 'berd', hats: 'p_head', vests: 'task', bags: 'hand', glasses: 'p_eyes', chains: 'teef', watches: 'p_lwrist' };
  const JOB = /work shirt|tactical polo|cargo jacket|navy jacket/i, LEGLESS = /running shorts/i;
  const rgb = hex => [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16));
  function nameOf(hex) {
    const a = rgb(hex);
    let best = 0, least = Infinity;
    ART_COL.forEach((c, i) => {
      const d = rgb(c).reduce((n, v, k) => n + (v - a[k]) ** 2, 0);
      if (d < least) { least = d; best = i; }
    });
    return ART_NAME[best];
  }
  function dress(p, g, cat, row) {
    const [coll, li, , colours] = row;
    p.picture = new URL(`../game/html/pics/${g}/${coll || 'base'}/${PREFIX[cat]}_${String(li).padStart(3, '0')}_a.webp`, location.href).pathname;
    p.textures = colours.length;
    p.colours = colours.map((main, texture) => ({ texture, main, name: nameOf(main) }));
    p.tags = p.slot === '11' ? tagsOf(row[2]) : p.tags;
  }
  const tagsOf = n => [/tank|waistcoat/i.test(n) ? 'sleeveless' : /t-shirt|v-neck|polo|short sleeve|work shirt/i.test(n) ? 'short sleeves' : 'long sleeves', ...(/hoodie/i.test(n) ? ['hood', 'hoodie'] : /jacket|blazer/i.test(n) ? ['jacket', 'open front'] : /sweater|cardigan/i.test(n) ? ['sweater'] : [])];
  window.samplePieces = () => {
    const out = drawn(), at = {}, byKey = new Map(out.map(p => [p.key, p]));
    for (const p of out) {
      const find = p.finds[0] && p.finds[0].kind;
      const cat = find === 'wrongSlot' ? 'legs' : CAT[p.slot], g = CLOTHES[p.g][cat] ? p.g : 'm', list = cat && CLOTHES[g][cat];
      if (!list || find === 'empty') continue;
      const special = find === 'job' ? list.filter(r => JOB.test(r[2])) : find === 'legless' ? list.filter(r => LEGLESS.test(r[2])) : find ? list : list.filter(r => !JOB.test(r[2]) && !LEGLESS.test(r[2]));
      const k = `${g}${cat}${find || ''}`, from = special.length ? special : list;
      at[k] = (at[k] || 0) + 1;
      dress(p, g, cat, from[(at[k] - 1) % from.length]);
    }
    for (const p of out) {
      const twin = p.finds[0] && byKey.get(p.finds[0].sameAs);
      if (twin) Object.assign(p, { picture: twin.picture, textures: twin.textures, colours: twin.colours, tags: twin.tags });
    }
    return out;
  };
  window.figure = (p, yaw) => p.picture ? picHTML(p, L.tex) : figure(p, yaw);

  const seen = new MutationObserver(() => {
    if (!document.getElementById('guide')) return;
    seen.disconnect();
    closeGuide();
    go('library');
  });
  seen.observe(document.body, { childList: true, subtree: true });
})();
