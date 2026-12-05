// the pretend head for the creator, the barber, the plastic surgeon and the tattoo parlour: what client/creator.lua sends
const HEAD = (() => {
  const OVERLAYS = { blemishes: 24, beard: 29, eyebrows: 34, ageing: 15, makeUp: 75, blush: 7, complexion: 12, sunDamage: 11, lipstick: 10, moleAndFreckles: 18, chestHair: 17, bodyBlemishes: 12 };
  const FEATURES = ['noseWidth', 'nosePeakHigh', 'nosePeakSize', 'noseBoneHigh', 'nosePeakLowering', 'noseBoneTwist', 'eyeBrownHigh', 'eyeBrownForward', 'cheeksBoneHigh', 'cheeksBoneWidth',
    'cheeksWidth', 'eyesOpening', 'lipsThickness', 'jawBoneWidth', 'jawBoneBackSize', 'chinBoneLowering', 'chinBoneLenght', 'chinBoneSize', 'chinHole', 'neckThickness'];
  const hex = rgb => '#' + rgb.map(v => v.toString(16).padStart(2, '0')).join('');
  // GetPedHairRgbColor 0-63
  const HAIR = [[28, 31, 33], [39, 42, 44], [49, 46, 46], [53, 38, 28], [75, 50, 31], [92, 59, 36], [109, 76, 53], [107, 80, 59], [118, 92, 69], [127, 104, 78], [153, 129, 93], [167, 147, 105],
    [175, 156, 112], [187, 160, 99], [214, 185, 123], [218, 195, 142], [159, 127, 89], [132, 80, 57], [104, 43, 31], [97, 18, 12], [100, 15, 10], [124, 20, 15], [160, 46, 25], [182, 75, 40],
    [162, 80, 47], [170, 78, 43], [98, 98, 98], [128, 128, 128], [170, 170, 170], [197, 197, 197], [70, 57, 85], [90, 63, 107], [118, 60, 118], [237, 116, 227], [235, 75, 147], [242, 153, 188],
    [4, 149, 158], [2, 95, 134], [2, 57, 116], [63, 161, 106], [33, 124, 97], [24, 92, 85], [182, 192, 52], [112, 169, 11], [67, 157, 19], [220, 184, 87], [229, 177, 3], [230, 145, 2],
    [242, 136, 49], [251, 128, 87], [226, 139, 88], [209, 89, 60], [206, 49, 32], [173, 9, 3], [136, 3, 2], [31, 24, 20], [41, 31, 25], [46, 34, 27], [55, 41, 30], [46, 34, 24], [35, 27, 21],
    [2, 2, 2], [112, 108, 102], [157, 122, 80]].map(hex);
  // close to GetPedMakeupRgbColor 0-63 (reds, pinks, plums, corals, nudes, browns, then bright ones), not the game's exact values
  const hsl = (h, s, l) => { s /= 100; l /= 100; const a = s * Math.min(l, 1 - l), f = n => { const k = (n + h / 30) % 12; return Math.round(255 * (l - a * Math.max(-1, Math.min(k - 3, 9 - k, 1)))); }; return [f(0), f(8), f(4)]; };
  const MAKEUP = [];
  for (const [h, s] of [[352, 70], [340, 62], [328, 55], [310, 40], [12, 68], [22, 45], [28, 30], [18, 38]]) for (const l of [22, 32, 42, 52, 62]) MAKEUP.push(hex(hsl(h, s, l)));
  for (const [h, s] of [[200, 70], [180, 60], [140, 50], [50, 80], [270, 55], [0, 0]]) for (const l of [30, 45, 60, 75]) MAKEUP.push(hex(hsl(h, s, l)));
  MAKEUP.length = 64;
  // the game's base hair (0-15, its own texture counts) and the first of one DLC; pictures in pics/m
  const HAIRS = [1, 6, 6, 6, 7, 6, 6, 7, 5, 7, 6, 6, 5, 6, 5, 6].map((textures, li) => ({ coll: 'base', li, textures }))
    .concat([...Array(12).keys()].map(li => ({ coll: 'mp_m_gunrunning_hair_01', li, textures: 1 })));
  // Look.SHOPS and the default prices in config.lua
  const SERVICES = {
    barber: [['hair', 40, { hair: ['style', 'texture'] }], ['hairColour', 30, { hair: ['color', 'highlight'] }], ['fade', 20, { fade: true }], ['eyebrows', 15, { overlays: ['eyebrows'] }],
      ['beard', 20, { overlays: ['beard'] }], ['chestHair', 15, { overlays: ['chestHair'] }], ['makeup', 25, { overlays: ['makeUp', 'blush', 'lipstick'] }]],
    surgeon: [['nose', 500, { features: FEATURES.slice(0, 6) }], ['eyebrows', 300, { features: ['eyeBrownHigh', 'eyeBrownForward'] }], ['cheeks', 400, { features: ['cheeksBoneHigh', 'cheeksBoneWidth', 'cheeksWidth'] }],
      ['eyes_mouth', 400, { features: ['eyesOpening', 'lipsThickness'], eyes: true }], ['jaw', 500, { features: ['jawBoneWidth', 'jawBoneBackSize'] }],
      ['chin', 400, { features: ['chinBoneLowering', 'chinBoneLenght', 'chinBoneSize', 'chinHole'] }], ['neck', 300, { features: ['neckThickness'] }]],
  };
  // a few tattoos per zone; in game the list and the names come from the game's own tattoo shops
  const INK = {
    ZONE_TORSO: ['Chest script', 'Rib cage roses', 'Sternum dagger', 'Back wings', 'Shoulder blade stars'],
    ZONE_HEAD: ['Neck stars', 'Behind the ear', 'Throat swallow'],
    ZONE_LEFT_ARM: ['Forearm clock', 'Upper arm tribal', 'Wrist line'],
    ZONE_RIGHT_ARM: ['Forearm rose', 'Sleeve koi', 'Elbow web'],
    ZONE_LEFT_LEG: ['Calf anchor', 'Thigh panther'],
    ZONE_RIGHT_LEG: ['Ankle band', 'Shin skull'],
  };
  const catalogue = [];
  for (const z in INK) INK[z].forEach((l, i) => catalogue.push({ c: 'demo_tattoos', n: `${z.slice(5).toLowerCase()}_${i}`, z, l, p: 120 + (l.length * 37) % 380 }));

  function start() {
    const overlays = {};
    for (const k in OVERLAYS) overlays[k] = { style: 0, opacity: 0, color: 0, secondColor: 0 };
    Object.assign(overlays.eyebrows, { style: 7, opacity: 0.9, color: 2 });
    Object.assign(overlays.beard, { style: 10, opacity: 0.8, color: 2 });
    return {
      headBlend: { shapeFirst: 25, shapeSecond: 4, shapeThird: 0, skinFirst: 25, skinSecond: 4, skinThird: 0, shapeMix: 0.55, skinMix: 0.4, thirdMix: 0 },
      faceFeatures: Object.fromEntries(FEATURES.map(k => [k, 0])), eyeColor: 3,
      hair: { coll: 'base', li: 4, texture: 0, color: 3, highlight: 0 }, headOverlays: overlays, fade: false, tattoos: [],
    };
  }
  let head = start();
  const choices = () => ({ hair: HAIRS, overlays: OVERLAYS, hairRgb: HAIR, makeupRgb: MAKEUP, fades: [] });
  function shop(kind) {
    const pay = ['cash', 'bank'];
    if (kind === 'tattoo') return { kind, pay, catalogue, remove: 50, max: 30, from: head };
    return { kind, pay, services: SERVICES[kind].map(([key, price, s]) => ({ key, price, ...s })), from: head };
  }
  return {
    // client/creator.lua: what the creator opens with
    open(kind, texts) {
      const fresh = kind === 'new';
      if (fresh) head = start();
      return { action: 'creator', head: WORLD.copy(head), choices: choices(), gender: 'm', split: false, exit: !fresh, shop: fresh ? undefined : WORLD.copy(shop(kind)), drafts: false,
        name: fresh ? 'Alex Morgan' : '', portraits: false, pictures: true, texts, lang: 'en', steps: fresh ? ['parents', 'face', 'hair', 'details'] : undefined };
    },
    save(d) { if (d && d.head) head = WORLD.copy(d.head); },
  };
})();
