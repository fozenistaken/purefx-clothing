local H = require('harness')

local FILES = {
  ['data/match_m.json'] = '{"tops":{"pack_m1:5":{"a":["",4],"s":{"t":["pack_m2",1]}}},"hide":{"11":["Pack_M1:9"],"p0":["pack_m1:3"]}}',
  ['data/match_f.json'] = false,
  ['data/script_data.json'] = [[{"version":1,"pieces":{
    "m:base:3:15":{"hidden":true},
    "m:pack_m1:11:6":{"removed":true,"hidden":true},
    "m:pack_m1:p0:4":{"price":70},
    "m:pack_m1:11:7":{"price":50,"colours":{"1":{"price":60},"2":{"removed":true},"3":{"hidden":true}},"arm":"m:base:3:2","shirt":"none",
      "item":{"label":"Black hoodie","description":"Warm","weight":450}},
    "m:pack_m1:11:8":{"job":"police","label":"Patrol shirt"},
    "f:pack_f1:4:1":{"price":5}}}]],
  ['data/gloves_m.json'] = '[{"c":"pack_m3","l":2,"t":3}]',
  ['data/gear_m.json'] = '[{"c":"pack_m3","l":105,"job":true},{"c":"","l":20}]',
  ['data/handless_m.json'] = '{":4":["pack_m4",1]}',
  ['data/items.json'] = '{"weight":200}',
  ['data/items_m.json'] = [[{"version":1,"pieces":[{"key":"m:pack_m1:9:1","id":"m_pack_m1_9_1","g":"m","slot":9,"collection":"pack_m1","index":1},
    {"key":"m:Pack_M1:11:20","id":"m_pack_m1_11_20","hidden":true,"aliasOf":"m_pack_m1_9_1","aliasKey":"m:pack_m1:9:1"},
    {"key":"m:pack_m1:11:21","hidden":true,"aliasOf":"x","aliasKey":"m:pack_m1:8:1"},
    {"key":"m:pack_m1:11:22","hidden":true,"aliasOf":"x","aliasKey":"m:base:11:3"},
    {"key":"m:pack_m1:11:23","hidden":true,"aliasOf":"x","aliasKey":"f:pack_m1:9:1"},
    {"key":"m:pack_m1:p0:5","hidden":true,"aliasOf":"x","aliasKey":"m:pack_m1:1:5"},
    {"key":"m:pack_m1:11:24","hidden":true,"aliasKey":5},5,{"key":7,"aliasKey":"m:pack_m1:9:1"},{"aliasKey":"m:pack_m1:9:1"}]}]],
}

local function env(files)
  local e = H.new({ files = files or FILES })
  e.load('config.lua')
  e.load('shared/locale.lua')
  e.load('shared/pieces.lua')
  e.load('shared/live.lua')
  return e
end

local function raw(over)
  local r = { cat = 'tops', coll = 'pack_m1', li = 5, tex = 0 }
  for k, v in pairs(over or {}) do r[k] = v end
  return r
end

H.test('a good piece keeps its collection, number and colour', function()
  local p = env().Pieces.clean('m', raw({ coll = 'Pack_M1', tex = 3 }))
  H.eq({ p.g, p.slot, p.coll, p.li, p.tex }, { 'm', 'top', 'Pack_M1', 5, 3 })
end)

H.test('bad pieces are refused', function()
  local P = env().Pieces
  local bad = {
    { li = 9 }, { li = 6 }, { li = 7, tex = 2 }, { li = 7, tex = 3 }, { li = 8 },
    { tex = 26 }, { tex = -1 }, { li = 4096 }, { li = -1 }, { li = 1.5 }, { li = 0 / 0 }, { li = '5x' }, { li = {} },
    { coll = 'a-b' }, { coll = ('a'):rep(65) }, { coll = 5 }, { cat = 'nope' }, { cat = {} }, { cat = 'gear' },
    { cat = 'hats', li = 3 }, { cat = 'gloves', coll = 'pack_m3', li = 3 }, { cat = 'decals', coll = 'pack_m3', li = 2 },
  }
  for i, b in ipairs(bad) do H.no(P.clean('m', raw(b)), 'bad piece ' .. i) end
  H.no(P.clean('m', nil))
  H.no(P.clean('m', 'x'))
end)

H.test('a job piece passes only with its own group', function()
  local P = env().Pieces
  H.ok(P.clean('m', raw({ li = 8 }), { police = true }))
  H.no(P.clean('m', raw({ li = 8 }), { fire = true }))
end)

H.test('gloves must be in the glove list', function()
  H.eq(env().Pieces.clean('m', raw({ cat = 'gloves', coll = 'pack_m3', li = 2 })).slot, 'gloves')
end)

H.test('only tops keep the undershirt choice', function()
  local P = env().Pieces
  local top = P.clean('m', raw({ shirt = 'bu', shirtTex = 1 }))
  H.eq({ top.shirt, top.shirtTex }, { 'bu', 1 })
  H.eq(P.clean('m', raw({ shirt = 'crop', shirtTex = 1 })).shirt, 'crop')
  H.eq(P.clean('m', raw({ shirt = 'x', shirtTex = 9 })).shirt, 'auto')
  H.eq(P.clean('m', raw({ cat = 'legs', li = 2, shirt = 'bu' })).shirt, nil)
end)

H.test('names, weights and pictures come from the app, then the defaults', function()
  local P = env().Pieces
  local p = P.clean('m', raw({ li = 7 }))
  H.eq({ p.label, p.description, p.weight }, { 'Black hoodie', 'Warm', 450 })
  local q = P.clean('m', raw({ tex = 1 }))
  H.eq({ q.label, q.weight }, { 'Tops', 200 })
  H.eq(q.description, 'pack_m1 · 5 · colour 2')
  H.eq(q.image, 'nui://purefx_wardrobe/html/pics/m/pack_m1/jbib_005_a.webp')
  H.eq(P.clean('m', raw({ coll = '', li = 2 })).description, 'Rockstar · 2 · colour 1')
end)

H.test('each price wins over the next one', function()
  local P = env().Pieces
  local saved = {}
  local function price(tex) return P.priceOf('m', 'tops', 'pack_m1', 7, tex, saved) end
  H.eq(price(1), 60)
  H.eq(price(0), 50)
  H.eq(P.priceOf('m', 'tops', 'pack_m1', 5, 0, saved), 100)
  saved['cat|m|tops'] = 10
  H.eq(P.priceOf('m', 'tops', 'pack_m1', 5, 0, saved), 10)
  H.eq(price(0), 50)
  saved['m|pack_m1|jbib|7'] = 20
  H.eq(price(1), 20)
  saved['m|pack_m1|jbib|7|1'] = 30
  H.eq(price(1), 30)
  H.eq(price(0), 20)
  H.eq(P.priceOf('m', 'hats', 'pack_m1', 4, 0, {}), 70)
end)

H.test('arms and undershirt chosen in the app come with the top', function()
  local P = env().Pieces
  H.eq(P.topChoice('m', 'pack_m1', 7), { arm = { '', 2 }, shirt = 'none' })
  H.eq(P.topChoice('m', 'pack_m1', 5), {})
end)

H.test('base pieces hidden in the app are hidden', function()
  H.ok(env().Pieces.hidden('m', '3', '', 15, 0))
  H.no(env().Pieces.hidden('m', '3', '', 14, 0))
end)

H.test('tops still waiting for their fit stay hidden, even when shown live', function()
  local files = {}
  for k, v in pairs(FILES) do files[k] = v end
  files['data/match_m.json'] = '{"tops":{},"hide":{"11":["pack_m1:13"]},"waiting":{"11":["Pack_M1:12"]}}'
  local P = env(files).Pieces
  P.setLive({ ['m:pack_m1:11:12'] = { hidden = false }, ['m:pack_m1:11:13'] = { hidden = false } })
  H.ok(P.hidden('m', '11', 'pack_m1', 12, 0))
  H.ok(P.listed('m', '11').hide['pack_m1:12'])
  H.no(P.clean('m', raw({ li = 12 })))
  H.no(P.hidden('m', '11', 'pack_m1', 13, 0))
  H.no(P.listed('m', '11').hide['pack_m1:13'])
  H.ok(P.clean('m', raw({ li = 5 })))
end)

H.test('gear, gloves and arms without hands load', function()
  local P = env().Pieces
  H.eq(#P.gear('m').list, 2)
  H.ok(P.gear('m').set['pack_m3:105'])
  H.eq(#P.gloves('m').list, 1)
  H.eq(P.handless('m').to[':4'], { 'pack_m4', 1 })
  H.eq(P.handless('m').from['pack_m4:1'], { '', 4 })
end)

H.test('missing files are empty lists and one line each', function()
  local e = env({ ['data/match_m.json'] = false, ['data/script_data.json'] = false, ['data/gloves_m.json'] = false, ['data/gear_m.json'] = false,
    ['data/handless_m.json'] = false, ['data/items.json'] = false })
  H.ok(e.Pieces.clean('m', raw()))
  H.ok(e.Pieces.clean('m', raw()))
  H.eq(#e.Pieces.gear('m').list, 0)
  local seen = {}
  for _, l in ipairs(e.printed) do H.no(seen[l], 'twice: ' .. l) seen[l] = true end
end)

H.test('a broken file is an empty list', function()
  local files = {}
  for k, v in pairs(FILES) do files[k] = v end
  files['data/script_data.json'] = '{"pieces":'
  H.ok(env(files).Pieces.clean('m', raw({ li = 6 })))
end)

H.test('uids are 16 hex characters and differ', function()
  local P = env().Pieces
  local a, b = P.newUid(), P.newUid()
  H.ok(a:match('^%x%x%x%x%x%x%x%x%x%x%x%x%x%x%x%x$'), a)
  H.no(a == b)
end)

H.test('price keys are checked', function()
  local P = env().Pieces
  for _, k in ipairs({ 'm|pack_m1|jbib|7', 'f||jbib|0|25', 'cat|m|tops' }) do H.ok(P.validPriceKey(k), k) end
  for _, k in ipairs({ 'x|a|b|1', 'cat|m|', 'm|a;b|jbib|1', ('m|' .. ('a'):rep(130) .. '|jbib|1'), 5, 'cat|m|tops|1' }) do H.no(P.validPriceKey(k), tostring(k)) end
end)

H.test('job pieces of a group are listed per slot', function()
  local set = env().Pieces.jobPieces('m', { police = true })
  H.ok(set['11']['pack_m1:8'])
  H.eq(env().Pieces.jobPieces('m', { fire = true })['11'], nil)
end)

local function owned(li, over)
  local p = { uid = 'u', g = 'm', slot = 'top', coll = 'pack_m1', li = li, tex = 1, label = 'Coat', description = 'own', shirt = 'bu', shirtTex = 1 }
  for k, v in pairs(over or {}) do p[k] = v end
  return p
end

H.test('an item of an old place is the piece at its new place', function()
  local P = env().Pieces
  local old = owned(20, { coll = 'PACK_M1', image = 'nui://old' })
  local now = P.now(old)
  H.eq(now, { uid = 'u', g = 'm', slot = 'vest', coll = 'pack_m1', li = 1, tex = 1, label = 'Coat', description = 'own', image = P.image('m', 'pack_m1', 'task', 1) })
  H.eq({ old.slot, old.li, old.shirt }, { 'top', 20, 'bu' })
  now = P.now(owned(22))
  H.eq({ now.slot, now.coll, now.li, now.shirt }, { 'top', '', 3, 'bu' })
  now = P.now(owned(5, { slot = 'hat' }))
  H.eq({ now.slot, now.li }, { 'mask', 5 })
end)

H.test('every other item is returned as it is', function()
  local P = env().Pieces
  for i, p in ipairs({ owned(1), owned(20, { g = 'f' }), owned(20, { slot = 'pants' }), owned(21), owned(23), owned(24), owned('x'), owned(20, { coll = 5 }), owned(20, { slot = 'nothing' }), owned(20, { g = 'x' }) }) do
    H.ok(P.now(p) == p, 'item ' .. i)
  end
end)

H.test('without an item list nothing changes and the defaults file still counts', function()
  local e = env({ ['data/items.json'] = '{"weight":200}' })
  local p = owned(20)
  H.ok(e.Pieces.now(p) == p)
  H.eq(env().Pieces.clean('m', raw()).weight, 200)
end)

H.test('the price list is built once and again after a live change', function()
  local e = H.new({ files = { ['data/script_data.json'] = '{"pieces":{"m:a:11:1":{"price":5}}}' }, noFiles = true })
  e.load('config.lua')
  e.Config.Locale = 'en'
  for _, f in ipairs({ 'shared/locale', 'shared/pieces', 'shared/live' }) do e.load(f .. '.lua') end
  local first = e.Pieces.listPrices('m')
  H.eq(first['m|a|jbib|1'], 5)
  H.ok(rawequal(first, e.Pieces.listPrices('m')))
  e.Live.put('piece', 'm:a:11:1', { label = 'x' })
  H.no(rawequal(first, e.Pieces.listPrices('m')))
  H.eq(e.Pieces.listPrices('m')['m|a|jbib|1'], 5)
end)

H.test('the checkered placeholder colours of the game are known, and an admin can show one', function()
  local P = env().Pieces
  H.no(P.placeholder('m', '11', '', 5, 0))
  H.ok(P.placeholder('m', '11', '', 5, 3))
  H.no(P.placeholder('m', '11', 'pack_m1', 5, 3))
  H.eq({ P.firstColour('m', '6', '', 0, 16), P.firstColour('m', '6', '', 1, 16) }, { 10, 0 })
  H.no(P.hidden('m', '11', '', 5, 3))
  P.setLive({ ['m:base:11:5'] = { colours = { ['3'] = { hidden = false } } } })
  H.no(P.placeholder('m', '11', '', 5, 3))
  H.ok(P.placeholder('m', '11', '', 5, 4))
end)

H.test('a piece with nothing but placeholders leaves the store, the bare chest stays', function()
  local P = env().Pieces
  H.ok(P.listed('m', '6').hide[':13'])
  H.no(P.listed('m', '6').hide[':0'])
  H.no(P.listed('m', '11').hide[':15'])
  H.no(P.listed('f', '11').hide[':15'])
  P.setLive({ ['m:base:6:13'] = { hidden = false } })
  H.no(P.listed('m', '6').hide[':13'])
end)
