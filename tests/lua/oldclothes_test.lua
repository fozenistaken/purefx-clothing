local H = require('harness')
local F = require('fakes')

local PARTS = {}
for c = 0, 11 do PARTS[#PARTS + 1] = tostring(c) end
for _, a in ipairs({ 0, 1, 2, 6, 7 }) do PARTS[#PARTS + 1] = 'p' .. a end

local function numbers(over)
  local out = {}
  for _, g in ipairs({ 'm', 'f' }) do
    out[g] = {}
    for _, p in ipairs(PARTS) do out[g][p] = { { '', 0, 200 } } end
  end
  out.m['11'] = { { '', 0, 300 }, { 'pack_m1', 0, 5 } }
  out.f['11'] = { { '', 0, 250 }, { 'pack_f1', 0, 3 } }
  for k, v in pairs(over or {}) do out[k] = v end
  return out
end

local function setup(framework, ped, files)
  local e = H.new({ files = files or {}, globals = { GetPlayerPed = function(s) return s end, GetEntityModel = function() return H.joaat(ped or 'mp_m_freemode_01') end } })
  for _, f in ipairs({ 'config.lua', 'shared/locale.lua', 'shared/pieces.lua', 'shared/live.lua', 'server/guard.lua' }) do e.load(f) end
  local t = { e = e, db = F.db(e), inv = F.inventory(e), fw = F.framework(e), ui = F.ui(e) }
  e.Bridge = { framework = t.fw.impl, inventory = t.inv.impl, ui = t.ui.impl, onReady = function(fn) fn() end, names = { framework = framework or 'qbox' } }
  e.Audit = { add = function() end, admin = function() return 'x' end }
  e.Store = { mint = function(p) t.n = (t.n or 0) + 1 p.uid, p.stamp = 'u' .. t.n, 's' return p end }
  for _, f in ipairs({ 'server/records.lua', 'server/worn.lua', 'server/rooms.lua', 'server/convert.lua', 'server/oldclothes.lua' }) do e.load(f) end
  e.load = load
  t.fw.impl.isAdmin = function(src) return src == 1 end
  return t
end

local function skin(model, comps, props)
  return { model = model, headBlend = { shapeFirst = 0 }, components = comps, props = props or {} }
end

local function gotGiven(t)
  local out = {}
  for _, n in ipairs(t.ui.notices) do if n.key == 'clothes_given' then out[#out + 1] = n end end
  return out
end

local function comp(id, d, tex) return { component_id = id, drawable = d, texture = tex or 0 } end

H.test('oldclothes: the number table is checked before it is used', function()
  local t = setup()
  local O = t.e.OldClothes
  H.ok(O.read(numbers()))
  H.no(O.read(nil))
  H.no(O.read({ m = numbers().m }))
  local bad = numbers()
  bad.m['11'][2] = { 'pack m1', 0, 5 }
  H.no(O.read(bad))
  bad = numbers()
  bad.f['4'] = { { '', 0, 0 } }
  H.no(O.read(bad))
  bad = numbers()
  bad.m['p0'] = nil
  H.no(O.read(bad))
end)

H.test('oldclothes: a run turns each look and saved outfit into one grant per character, marks the outfits, adds job uniforms', function()
  local t = setup()
  local S = t.db
  S.oldLooks = {
    { citizenid = 'A', model = 'mp_m_freemode_01', skin = t.e.json.encode(skin('mp_m_freemode_01', { comp(11, 301, 2), comp(4, 25), comp(6, 34) })) },
    { citizenid = 'Q', model = '1885233650', skin = '{"face":{}}' },
  }
  S.oldOutfits = {
    { id = 1, citizenid = 'A', model = 'mp_m_freemode_01', components = t.e.json.encode({ comp(11, 300), comp(4, 25), comp(1, 0) }), props = t.e.json.encode({ { prop_id = 0, drawable = 7, texture = 1 } }) },
    { id = 2, citizenid = 'A', model = 'mp_f_freemode_01', components = t.e.json.encode({ comp(11, 251) }), props = '[]' },
    { id = 3, citizenid = 'B', model = 'mp_m_freemode_01', components = t.e.json.encode({ comp(11, 302) }), props = '[]' },
  }
  S.oldBosses = {
    { job_name = 'police', type = 'Job', minrank = 2, name = 'Patrol', gender = 'male', components = t.e.json.encode({ comp(11, 304), comp(4, 30) }), props = t.e.json.encode({ { prop_id = 0, drawable = -1, texture = 0 } }) },
    { job_name = 'ballas', type = 'Gang', minrank = 0, name = 'Colours', gender = 'male', components = '[]', props = '[]' },
  }
  local c = t.e.OldClothes.run(t.e.OldClothes.read(numbers()))
  H.eq({ c.chars, c.worn, c.extra, c.outfits, c.uniforms, c.gangs, c.unread }, { 2, 2, 3, 3, 1, 1, 1 })
  H.eq(S.grants.A.worn, { { cat = 'tops', slot = 'top', coll = 'pack_m1', li = 1, tex = 2 }, { cat = 'legs', slot = 'pants', coll = '', li = 25, tex = 0 } })
  H.eq(S.grants.A.pieces, { { cat = 'hats', slot = 'hat', coll = '', li = 7, tex = 1 }, { cat = 'tops', slot = 'top', coll = 'pack_m1', li = 0, tex = 0 } })
  H.eq(S.grants.B.pieces, { { cat = 'tops', slot = 'top', coll = 'pack_m1', li = 2, tex = 0 } })
  local o1 = t.e.json.decode(S.oldOutfits[1].components)
  H.eq(o1[1], { component_id = 11, drawable = 300, texture = 0, slot = 'top', collection = 'pack_m1', ['local'] = 0 })
  H.eq(o1[3], { component_id = 1, drawable = 0, texture = 0, slot = 'mask' })
  H.eq(t.e.json.decode(S.oldOutfits[2].components)[1].collection, 'pack_f1')
  local u = S.uniforms[next(S.uniforms)]
  H.eq({ u.job, u.name, u.model, u.minGrade, u.pieces['11'], u.pieces['4'], u.pieces.p0 }, { 'police', 'Patrol', 'm', 2, { 'pack_m1', 4, 0 }, { '', 30, 0 }, { '', -1, 0 } })

  local again = t.e.OldClothes.run(t.e.OldClothes.read(numbers()))
  H.eq({ again.chars, again.outfits, again.uniforms }, { 0, 0, 0 })
end)

H.test('oldclothes: the grant is given once at load; worn pieces go on, outfit pieces into the pockets', function()
  local t = setup()
  t.db.grants.A = { g = 'm', given = false,
    worn = { { cat = 'tops', slot = 'top', coll = 'pack_m1', li = 1, tex = 2 } },
    pieces = { { cat = 'hats', slot = 'hat', coll = '', li = 7, tex = 1 } } }
  for _, fn in ipairs(t.fw.loaded) do fn(1, 'A') end
  t.e.advance(5000)
  local worn, held = {}, {}
  for _, r in pairs(t.db.worn) do if r.char == 'A' and r.slot then worn[r.slot] = r.piece.coll .. ':' .. r.piece.li end end
  for _, x in ipairs(t.inv.impl.list(1) or {}) do held[#held + 1] = x.piece.slot end
  H.eq({ worn, held, t.db.grants.A.given }, { { top = 'pack_m1:1' }, { 'hat' }, true })
  H.eq(#gotGiven(t), 1)
  for _, fn in ipairs(t.fw.loaded) do fn(1, 'A') end
  t.e.advance(5000)
  H.eq(#gotGiven(t), 1)
end)

H.test('oldclothes: a character is dressed for its own body while the ped of the login is still another one', function()
  local t = setup('qbcore', 'player_zero')
  t.db.grants.A = { g = 'f', given = false, worn = { { cat = 'tops', slot = 'top', coll = 'pack_f1', li = 1, tex = 0 } }, pieces = { { cat = 'legs', slot = 'pants', coll = '', li = 7, tex = 0 } } }
  for _, fn in ipairs(t.fw.loaded) do fn(1, 'A') end
  t.e.advance(5000)
  local worn, held = {}, {}
  for _, r in pairs(t.db.worn) do if r.slot then worn[r.slot] = r.piece.g .. r.piece.li end end
  for _, x in ipairs(t.inv.impl.list(1)) do held[#held + 1] = x.piece.slot end
  H.eq({ worn, held }, { { top = 'f1' }, { 'pants' } })
end)

H.test('oldclothes: a waiting piece whose place moved since is still given', function()
  local MOVED = '{"pieces":[{"key":"m:pack_m1:11:1","aliasOf":"x","aliasKey":"m:pack_m1:9:4"}]}'
  local t = setup(nil, nil, { ['data/items_m.json'] = MOVED })
  local old = { cat = 'tops', slot = 'top', coll = 'pack_m1', li = 1, tex = 2 }
  t.db.grants.A = { g = 'm', given = false, worn = { old }, pieces = { old } }
  for _, fn in ipairs(t.fw.loaded) do fn(1, 'A') end
  t.e.advance(5000)
  H.eq({ select(2, next(t.db.worn)).piece.li, #t.inv.impl.list(1) }, { 1, 1 })
  t = setup(nil, nil, { ['data/items_m.json'] = MOVED, ['data/script_data.json'] = '{"pieces":{"m:pack_m1:11:1":{"hidden":true}}}' })
  t.db.grants.A = { g = 'm', given = false, worn = { old }, pieces = {} }
  for _, fn in ipairs(t.fw.loaded) do fn(1, 'A') end
  t.e.advance(5000)
  local p = select(2, next(t.db.worn)).piece
  H.eq({ p.slot, p.li, p.tex }, { 'vest', 4, 2 })
end)

H.test('oldclothes: a grant waits for the inventory, and for the next login when that does not load', function()
  local t = setup()
  t.db.grants.A = { g = 'm', given = false, worn = {}, pieces = { { cat = 'hats', slot = 'hat', coll = '', li = 7, tex = 1 } } }
  t.inv.loaded = false
  for _, fn in ipairs(t.fw.loaded) do t.e.spawn(fn, 1, 'A') end
  t.e.advance(60000)
  H.eq({ t.db.grants.A.given, next(t.db.worn) }, { false })
  for _, fn in ipairs(t.fw.loaded) do t.e.spawn(fn, 1, 'A') end
  t.e.advance(2000)
  t.inv.loaded = true
  t.e.advance(2000)
  H.eq({ t.db.grants.A.given, #t.inv.impl.list(1), next(t.db.worn) }, { true, 1 })
end)

H.test('oldclothes: a run that stops before the outfits are marked loses none of their pieces', function()
  local t = setup()
  t.db.oldOutfits = { { id = 3, citizenid = 'B', model = 'mp_m_freemode_01', components = t.e.json.encode({ comp(11, 302) }), props = '[]' } }
  local put = t.e.DB.oldOutfitsPut
  t.e.DB.oldOutfitsPut = function() return nil end
  H.no(t.e.OldClothes.run(t.e.OldClothes.read(numbers())))
  t.e.DB.oldOutfitsPut = put
  t.e.DB.grantsAdd, put = function() error('no database') end, t.e.DB.grantsAdd
  t.db.grants = {}
  H.no(pcall(t.e.OldClothes.run, t.e.OldClothes.read(numbers())))
  t.e.DB.grantsAdd = put
  H.eq(t.e.OldClothes.run(t.e.OldClothes.read(numbers())).outfits, 1)
  H.eq(#t.db.grants.B.pieces, 1)
end)

H.test('oldclothes: only an admin in game who was asked may send the numbers', function()
  local t = setup()
  local M = t.e.OldClothes.MODES
  M.clothesrun(0)
  H.eq(#t.e.sentTo('purefx_wardrobe:oldNumbers'), 0)
  H.eq({ t.ui.call('oldNumbers', 1, numbers()) }, { false, 'failed' })
  H.ok(M.clothesrun(1))
  H.eq(#t.e.sentTo('purefx_wardrobe:oldNumbers'), 1)
  H.eq({ t.ui.call('oldNumbers', 2, numbers()) }, { false, 'failed' })
  H.ok(t.ui.call('oldNumbers', 1, numbers()))
  H.eq({ t.ui.call('oldNumbers', 1, numbers()) }, { false, 'failed' })
  t.e.Bridge.names.framework = 'whip'
  H.no(M.clothesrun(1))
end)

H.test('oldclothes client: the table is read from local peds of both models, in runs, and the peds are removed', function()
  local made, removed, sent = 0, 0, nil
  local e = H.new({ side = 'client', globals = {
    RequestModel = function() end, HasModelLoaded = function() return true end, PlayerPedId = function() return 1 end,
    GetEntityCoords = function() return H.vec(0, 0, 70) end, SetModelAsNoLongerNeeded = function() end,
    CreatePed = function(_, _, _, _, _, _, network) made = made + 1 return network and 0 or 5 end,
    FreezeEntityPosition = function() end, SetEntityVisible = function() end, DeleteEntity = function() removed = removed + 1 end,
    GetNumberOfPedDrawableVariations = function(_, c) return c == 11 and 5 or 1 end, GetNumberOfPedPropDrawableVariations = function() return 0 end,
    GetPedCollectionNameFromDrawable = function(_, _, d) return d < 3 and '' or 'pack' end,
    GetPedCollectionLocalIndexFromDrawable = function(_, _, d) return d < 3 and d or d - 3 end,
    GetPedCollectionNameFromProp = function() return '' end, GetPedCollectionLocalIndexFromProp = function(_, _, d) return d end } })
  e.Bridge = { ui = { call = function(name, t) sent = { name, t } end } }
  e.load('client/oldnumbers.lua')
  e.fire('purefx_wardrobe:oldNumbers', 7)
  e.advance(100)
  H.eq(sent, nil)
  e.fire('purefx_wardrobe:oldNumbers', 65535)
  e.advance(100)
  H.eq({ made, removed, sent[1], sent[2].m['11'], sent[2].f['4'], sent[2].f.p0 }, { 2, 2, 'oldNumbers', { { '', 0, 3 }, { 'pack', 0, 2 } }, { { '', 0, 1 } }, {} })
end)
