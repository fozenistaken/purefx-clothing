local H = require('harness')
local F = require('fakes')

local function piece(uid, slot, over)
  local p = { uid = uid, g = 'm', slot = slot, coll = 'pack_m1', li = 1, tex = 0, label = 'x', description = 'y' }
  for k, v in pairs(over or {}) do p[k] = v end
  return p
end

local function setup()
  local e = H.new({ files = {}, globals = { GetPlayerPed = function(s) return s end, GetEntityModel = function() return H.joaat('mp_m_freemode_01') end } })
  e.load('config.lua')
  e.load('shared/locale.lua')
  e.load('shared/pieces.lua')
  e.load('shared/live.lua')
  e.load('server/guard.lua')
  local t = { e = e, db = F.db(e), inv = F.inventory(e), fw = F.framework(e), ui = F.ui(e) }
  e.Bridge = { framework = t.fw.impl, inventory = t.inv.impl, ui = t.ui.impl, onReady = function(fn) fn() end }
  e.Audit = { add = function() end, admin = function() return 'x' end }
  e.load('server/records.lua')
  e.load('server/worn.lua')
  e.load('server/rooms.lua')
  e.load('server/outfits.lua')
  for _, fn in ipairs(t.fw.loaded) do fn(1, 'A') end
  e.advance(5000)
  function t.call(...) return t.ui.call('outfits', 1, ...) end
  function t.worn()
    local out = {}
    for uid, r in pairs(t.db.worn) do if r.char == 'A' and r.slot then out[r.slot] = uid end end
    return out
  end
  return t
end

local PED = { { component_id = 11, drawable = 301, texture = 0 }, { component_id = 4, drawable = 25, texture = 0 }, { component_id = 3, drawable = 4, texture = 0 } }

H.test('outfits: a save takes the worn pieces from the server, keeps illenium numbers, and wearing it puts owned pieces back', function()
  local t = setup()
  t.inv.give(1, 4, piece('a', 'top'))
  t.inv.give(1, 5, piece('b', 'pants', { coll = '', li = 25 }))
  H.ok(t.ui.call('wear', 1, 4))
  H.ok(t.ui.call('wear', 1, 5))
  H.eq(t.call('save', 'Work', PED, {}).outfits[1].name, 'Work')
  local row = t.db.pOutfits[next(t.db.pOutfits)]
  H.eq({ row.citizenid, row.model, row.outfitname, #row.components, #row.props }, { 'A', 'mp_m_freemode_01', 'Work', 12, 5 })
  H.eq(row.components[12], { component_id = 11, drawable = 301, texture = 0, slot = 'top', collection = 'pack_m1', ['local'] = 1 })
  H.eq(row.components[4], { component_id = 3, drawable = 4, texture = 0 })
  H.eq({ t.call('save', 'work', PED, {}) }, { false, 'room_exists' })
  H.ok(t.e.Worn.strip(1))
  local list = t.call('list')
  H.eq({ list.outfits[1].name, list.max }, { 'Work', 20 })
  local r = t.call('wear', list.outfits[1].id)
  H.eq({ r.missing, t.worn() }, { {}, { top = 'a', pants = 'b' } })
end)

H.test('outfits: share codes copy an outfit to another character; others cannot touch it', function()
  local t = setup()
  t.inv.give(1, 4, piece('a', 'top'))
  H.ok(t.ui.call('wear', 1, 4))
  H.ok(t.call('save', 'Work', PED, {}))
  local id = t.call('list').outfits[1].id
  local c = t.call('code', id).code
  H.eq({ #c, t.call('code', id).code }, { 10, c })
  t.fw.chars[1] = 'B'
  H.eq({ t.call('rename', id, 'Mine') }, { false, 'room_notfound' })
  H.eq({ t.call('import', 'NOPE') }, { false, 'outfit_code' })
  H.ok(t.call('import', c:lower(), 'From A'))
  H.eq(t.call('list').outfits[1].name, 'From A')
end)

H.test('outfits: an illenium row without PureFX keys maps by component, and the empty drawables are empty', function()
  local t = setup()
  local o = { components = { { component_id = 11, drawable = 55, texture = 2 }, { component_id = 1, drawable = 0, texture = 0 }, { component_id = 4, drawable = t.e.Config.Off.m[4] or 61, texture = 0 } },
    props = { { prop_id = 0, drawable = 7, texture = 1 }, { prop_id = 1, drawable = -1, texture = 0 } } }
  local w = t.e.Outfits.wanted(o, 'm')
  H.eq({ w.top, w.hat, w.mask, w.glasses }, { { '', 55, 2 }, { '', 7, 1 }, nil, nil })
end)
