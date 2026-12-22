local H = require('harness')
local F = require('fakes')

local MALE, FEMALE = H.joaat('mp_m_freemode_01'), H.joaat('mp_f_freemode_01')

local function piece(uid, slot, over)
  local p = { uid = uid, g = 'm', slot = slot or 'top', coll = 'pack_m1', li = 1, tex = 0, label = 'x', description = 'y' }
  for k, v in pairs(over or {}) do p[k] = v end
  return p
end

local function setup(opts)
  local e = H.new({ files = opts and opts.files or {}, globals = { GetPlayerPed = function(s) return s end } })
  local model = MALE
  e.GetEntityModel = function() return model end
  e.load('config.lua')
  e.load('shared/locale.lua')
  e.load('shared/pieces.lua')
  e.load('shared/live.lua')
  e.load('server/guard.lua')
  local t = { e = e, db = F.db(e), inv = F.inventory(e, opts), fw = F.framework(e), ui = F.ui(e) }
  function t.model(m) model = m end
  e.Bridge = { framework = t.fw.impl, inventory = t.inv.impl, ui = t.ui.impl, onReady = function(fn) fn() end }
  e.load('server/records.lua')
  e.load('server/worn.lua')
  function t.run(fn, ...)
    local r = e.spawn(fn, ...)
    e.advance(5000)
    return table.unpack(r.values, 1, r.values.n)
  end
  function t.login(src)
    for _, fn in ipairs(t.fw.loaded) do fn(src, t.fw.chars[src]) end
    e.advance(5000)
  end
  function t.worn(char)
    local out = {}
    for uid, r in pairs(t.db.worn) do if r.char == char and r.slot then out[r.slot] = uid end end
    return out
  end
  function t.lastNotice() return t.ui.notices[#t.ui.notices] and t.ui.notices[#t.ui.notices].key end
  t.login(1)
  return t
end

local function outside(t, uid)
  local n = 0
  for _, bag in pairs(t.inv.bag) do for _, p in pairs(bag) do if p.uid == uid then n = n + 1 end end end
  return n
end

H.test('wearing moves the item from the pocket to its slot', function()
  local t = setup()
  t.inv.give(1, 4, piece('a'))
  H.ok(t.run(t.e.Worn.wear, 1, 4))
  H.eq(t.worn('A'), { top = 'a' })
  H.eq(outside(t, 'a'), 0)
  local sent = t.e.sentTo('purefx_wardrobe:worn')
  H.eq(sent[#sent].args[1].top[1], 'pack_m1')
end)

H.test('two wear requests for one item: one is worn, one refused, nothing doubled', function()
  local t = setup({ wait = 50 })
  t.inv.give(1, 4, piece('a'))
  local one = t.e.spawn(t.e.Worn.wear, 1, 4)
  local two = t.e.spawn(t.e.Worn.wear, 1, 4)
  t.e.advance(5000)
  H.eq({ one.values[1], two.values[1] }, { true, false })
  H.eq(t.worn('A'), { top = 'a' })
  H.eq(outside(t, 'a'), 0)
end)

H.test('the take fails: nothing is written', function()
  local t = setup()
  t.inv.give(1, 4, piece('a'))
  t.inv.fail.take = true
  H.no(t.run(t.e.Worn.wear, 1, 4))
  H.eq(t.worn('A'), {})
  H.eq(outside(t, 'a'), 1)
end)

H.test('the write fails: the item is back', function()
  local t = setup()
  t.inv.give(1, 4, piece('a'))
  t.db.fail.wornReal = true
  H.no(t.run(t.e.Worn.wear, 1, 4))
  H.eq(t.worn('A'), {})
  H.eq(t.inv.bag[1][4].uid, 'a')
end)

H.test('wearing over a worn piece gives that one back', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.inv.give(1, 2, piece('b'))
  H.ok(t.run(t.e.Worn.wear, 1, 2))
  H.eq(t.worn('A'), { top = 'b' })
  H.eq(t.inv.uids(1), { 'a' })
end)

H.test('a full inventory still swaps, because the new piece leaves its place', function()
  local t = setup({ size = 1 })
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.inv.give(1, 1, piece('b'))
  H.ok(t.run(t.e.Worn.wear, 1, 1))
  H.eq(t.inv.uids(1), { 'a' })
end)

H.test('no room for what comes off: everything stays and the player is told', function()
  local t = setup({ size = 2 })
  t.inv.give(1, 1, piece('g', 'gloves'))
  t.run(t.e.Worn.wear, 1, 1)
  t.inv.give(1, 1, piece('x', 'hat'))
  t.inv.give(1, 2, piece('y', 'hat'))
  local ok = t.run(t.e.Worn.takeOff, 1, 'gloves')
  H.no(ok)
  H.eq(t.worn('A'), { gloves = 'g' })
  H.eq(t.inv.uids(1), { 'x', 'y' })
  H.eq(t.lastNotice(), 'no_room_takeoff')
end)

H.test('gloves push off the decal and the other way round', function()
  local t = setup()
  t.inv.give(1, 1, piece('g', 'gloves'))
  t.run(t.e.Worn.wear, 1, 1)
  t.inv.give(1, 1, piece('d', 'decal'))
  H.ok(t.run(t.e.Worn.wear, 1, 1))
  H.eq(t.worn('A'), { decal = 'd' })
  H.eq(t.inv.uids(1), { 'g' })
  local at
  for s in pairs(t.inv.bag[1]) do at = s end
  H.ok(t.run(t.e.Worn.wear, 1, at))
  H.eq(t.worn('A'), { gloves = 'g' })
end)

H.test('a piece for the other model is refused and never dressed', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.inv.give(1, 2, piece('f', 'top', { g = 'f' }))
  t.run(t.e.Worn.wear, 1, 1)
  H.no(t.run(t.e.Worn.wear, 1, 2))
  H.eq(t.lastNotice(), 'wear_other_model')
  t.model(FEMALE)
  t.e.Worn.push(1)
  local sent = t.e.sentTo('purefx_wardrobe:worn')
  H.eq(sent[#sent].args[1].top, nil)
end)

H.test('an item that is already worn somewhere is a copy: destroyed and logged', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.login(2)
  t.inv.give(2, 1, piece('a'))
  H.no(t.run(t.e.Worn.wear, 2, 1))
  H.eq(outside(t, 'a'), 0)
  H.eq(t.worn('A'), { top = 'a' })
  H.eq(t.worn('B'), {})
  H.eq(t.lastNotice(), 'wear_copy')
  H.ok(table.concat(t.e.printed, '\n'):find('copy'))
end)

H.test('an item without a uid or with a slot that does not exist is refused', function()
  local t = setup()
  t.inv.give(1, 1, piece(nil))
  t.inv.give(1, 2, piece('b', 'wings'))
  H.no(t.run(t.e.Worn.wear, 1, 1))
  H.no(t.run(t.e.Worn.wear, 1, 2))
  H.no(t.run(t.e.Worn.wear, 1, 9))
  H.eq(outside(t, 'b'), 1)
end)

H.test('taking off gives the item back and the row waits', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
  H.eq(t.inv.uids(1), { 'a' })
  H.eq(t.worn('A'), {})
  H.ok(t.db.worn.a, 'row is kept until the inventory has saved')
end)

H.test('the row goes when ten minutes passed or the player left', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.run(t.e.Worn.takeOff, 1, 'top')
  t.e.advance(10 * 60 * 1000)
  H.eq(t.db.worn.a, nil)
  t.inv.bag[1] = {}
  t.inv.give(1, 1, piece('b'))
  t.run(t.e.Worn.wear, 1, 1)
  t.run(t.e.Worn.takeOff, 1, 'top')
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  H.eq(t.db.worn.b, nil)
end)

H.test('wearing it again in that time works, also for someone it was given to', function()
  local t = setup()
  t.login(2)
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.run(t.e.Worn.takeOff, 1, 'top')
  H.ok(t.run(t.e.Worn.wear, 1, 1))
  t.run(t.e.Worn.takeOff, 1, 'top')
  local real = t.inv.bag[1][1]
  t.inv.bag[1] = {}
  t.inv.give(2, 1, real)
  H.ok(t.run(t.e.Worn.wear, 2, 1))
  H.eq(t.worn('B'), { top = 'a' })
  t.e.advance(20 * 60 * 1000)
  H.eq(t.worn('B'), { top = 'a' })
end)

H.test('a crash after taking off: the piece is back on at the next login', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.run(t.e.Worn.takeOff, 1, 'top')
  t.inv.bag[1] = {}
  t.login(1)
  H.eq(t.worn('A'), { top = 'a' })
  H.eq(outside(t, 'a'), 0)
end)

H.test('a crash after the inventory saved: the piece stays in the pocket only', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.run(t.e.Worn.takeOff, 1, 'top')
  t.login(1)
  H.eq(t.worn('A'), {})
  H.eq(t.db.worn.a, nil)
  H.eq(outside(t, 'a'), 1)
end)

H.test('an inventory that has not loaded yet settles nothing', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.run(t.e.Worn.takeOff, 1, 'top')
  t.inv.loaded = false
  for _, fn in ipairs(t.fw.loaded) do t.e.spawn(fn, 1, 'A') end
  t.e.advance(60000)
  H.ok(t.db.worn.a)
  H.eq(t.worn('A'), {})
end)

H.test('the player leaves while taking off: the piece is not lost', function()
  local t = setup({ wait = 100 })
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.e.spawn(t.e.Worn.takeOff, 1, 'top')
  t.e.advance(50)
  t.fw.chars[1] = nil
  t.inv.gone = true
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  t.e.advance(5000)
  H.eq(outside(t, 'a'), 0)
  t.fw.chars[1], t.inv.gone = 'A', false
  t.login(1)
  H.eq(t.worn('A'), { top = 'a' })
end)

H.test('the player leaves while wearing: the piece is not lost', function()
  local t = setup({ wait = 100 })
  t.inv.give(1, 1, piece('a'))
  t.e.spawn(t.e.Worn.wear, 1, 1)
  t.e.advance(50)
  t.fw.chars[1] = nil
  t.inv.gone = true
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  t.e.advance(5000)
  t.fw.chars[1], t.inv.gone = 'A', false
  t.login(1)
  H.eq(outside(t, 'a') + (t.worn('A').top == 'a' and 1 or 0), 1)
end)

H.test('a character switch while wearing puts nothing on the other character', function()
  local t = setup({ wait = 100 })
  t.inv.give(1, 1, piece('a'))
  t.e.spawn(t.e.Worn.wear, 1, 1)
  t.e.advance(50)
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  t.fw.chars[1] = 'C'
  t.inv.gone = true
  t.e.advance(5000)
  H.eq(t.worn('C'), {})
  H.eq(t.db.worn.a.char, 'A')
end)

H.test('what is worn cannot come off while wearing: the new piece goes back to its place', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.inv.give(1, 5, piece('b'))
  t.inv.fail.carry = true
  H.no(t.run(t.e.Worn.wear, 1, 5))
  H.eq(t.worn('A'), { top = 'a' })
  H.eq(t.inv.bag[1][5].uid, 'b')
  H.eq(t.lastNotice(), 'no_room_takeoff')
end)

H.test('a character switch while wearing leaves the old clothes on the old character', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.inv.give(1, 1, piece('b'))
  local take = t.inv.impl.take
  t.inv.impl.take = function(...)
    t.e.Wait(100)
    return take(...)
  end
  t.e.spawn(t.e.Worn.wear, 1, 1)
  t.e.advance(50)
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  t.fw.chars[1] = 'C'
  t.e.advance(5000)
  H.eq(t.worn('A'), { top = 'a' })
  H.eq(t.db.worn.b.char, 'A')
  H.eq(t.inv.uids(1), {})
end)

H.test('the player leaves after the row was cleared and before the item arrived: not lost', function()
  local t = setup({ wait = 100 })
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.e.spawn(t.e.Worn.takeOff, 1, 'top')
  t.e.advance(150)
  H.eq(t.db.worn.a.slot, nil)
  t.fw.chars[1] = nil
  t.inv.gone = true
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  t.e.advance(5000)
  t.fw.chars[1], t.inv.gone = 'A', false
  t.login(1)
  H.eq(t.worn('A'), { top = 'a' })
end)

H.test('take everything off stops at the first piece that does not fit', function()
  local t = setup({ size = 1 })
  t.inv.give(1, 1, piece('a', 'hat'))
  t.run(t.e.Worn.wear, 1, 1)
  t.inv.give(1, 1, piece('b', 'top'))
  t.run(t.e.Worn.wear, 1, 1)
  H.no(t.run(t.e.Worn.strip, 1))
  H.eq(t.worn('A'), { top = 'b' })
  H.eq(t.lastNotice(), 'no_room_take_all')
end)

H.test('a new piece is worn at once; without room for the old one it goes in the pocket', function()
  local t = setup({ size = 1 })
  H.ok(t.run(t.e.Worn.wearNew, 1, piece('n1')))
  H.eq(t.worn('A'), { top = 'n1' })
  H.ok(t.run(t.e.Worn.wearNew, 1, piece('n2')))
  H.eq(t.worn('A'), { top = 'n2' })
  H.eq(t.inv.uids(1), { 'n1' })
  H.no(t.run(t.e.Worn.wearNew, 1, piece('n3')))
  H.eq(t.worn('A'), { top = 'n2' })
end)

H.test('the worn exports keep their names', function()
  local t = setup()
  t.e.load('server/live.lua')
  t.e.load('server/api.lua')
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  H.eq(t.e.ownExports.slotOf('top'), 9)
  H.eq(t.e.ownExports.wornOf(1).top.uid, 'a')
  H.ok(t.e.ownExports.pushWorn)
  H.ok(t.run(t.e.ownExports.takeOff, 1, 9))
  H.eq(t.worn('A'), {})
end)

H.test('the calls check what the client sends', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  H.no(t.ui.call('wear', 1, {}))
  H.no(t.ui.call('wear', 1, 0 / 0))
  H.no(t.ui.call('takeOff', 1, 'wings'))
  H.no(t.ui.call('takeOff', 1, {}))
  H.ok(t.ui.call('wear', 1, 1))
  H.ok(t.ui.call('takeOff', 1, 'top'))
  for name, o in pairs(t.ui.opts) do H.ok(o.rate and o.rate >= 100, name .. ' has a rate') end
end)

H.test('a piece can come back to the slot the player dropped it on', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  H.ok(t.ui.call('takeOff', 1, 'top', 4))
  H.eq(t.inv.impl.get(1, 4).uid, 'a')
  t.run(t.e.Worn.wear, 1, 4)
  H.ok(t.ui.call('takeOff', 1, 'top', {}))
  H.eq(t.inv.impl.get(1, 1).uid, 'a')
end)

H.test('using the item wears it', function()
  local t = setup()
  t.inv.give(1, 3, piece('a'))
  t.run(t.inv.used, 1, 3)
  H.eq(t.worn('A'), { top = 'a' })
end)

H.test('the wardrobe lists what is worn and what is in the pockets', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.inv.give(1, 2, piece('b', 'hat'))
  t.run(t.e.Worn.wear, 1, 1)
  local w = t.ui.call('wardrobe', 1)
  H.eq(w.worn.top.label, 'x')
  H.eq(#w.list, 1)
  H.eq(w.list[1].slot, 2)
  H.eq(w.list[1].key, 'hat')
  H.plain(w)
end)

H.test('every piece keeps one number while the player is on, worn or carried', function()
  local t = setup()
  t.inv.give(1, 1, piece('a'))
  t.inv.give(1, 2, piece('b', 'hat'))
  local before = t.ui.call('wardrobe', 1)
  local a, b = before.list[1].id, before.list[2].id
  H.ok(a and b and a ~= b)
  t.run(t.e.Worn.wear, 1, 1)
  local w = t.ui.call('wardrobe', 1)
  H.eq({ w.worn.top.id, w.list[1].id }, { a, b })
  t.run(t.e.Worn.takeOff, 1, 'top')
  local back = {}
  for _, x in ipairs(t.ui.call('wardrobe', 1).list) do back[x.key] = x.id end
  H.eq(back, { top = a, hat = b })
end)

H.test('an uid never leaves the server', function()
  local t = setup()
  t.inv.give(1, 1, piece('a1b2'))
  t.inv.give(1, 2, piece('c3d4', 'hat'))
  t.run(t.e.Worn.wear, 1, 1)
  local json = require('json')
  H.no(json.encode(t.ui.call('wardrobe', 1)):find('c3d4'))
  for _, s in ipairs(t.e.sent) do H.no(json.encode(s.args):find('a1b2')) end
end)

local ALIAS = { files = { ['data/items_m.json'] = '{"pieces":[{"key":"m:pack_m1:11:1","aliasOf":"x","aliasKey":"m:pack_m1:9:4"}]}' } }

H.test('an item of an old place is worn in the slot of its new place and comes off as the new piece', function()
  local t = setup(ALIAS)
  t.inv.give(1, 4, piece('a'))
  t.inv.give(1, 5, piece('b', 'top', { li = 2 }))
  H.ok(t.run(t.e.Worn.wear, 1, 5))
  H.ok(t.run(t.e.Worn.wear, 1, 4))
  H.eq(t.worn('A'), { top = 'b', vest = 'a' })
  H.eq({ t.db.worn.a.piece.slot, t.db.worn.a.piece.li }, { 'vest', 4 })
  local sent = t.e.sentTo('purefx_wardrobe:worn')
  H.eq({ sent[#sent].args[1].vest[2], sent[#sent].args[1].top[2] }, { 4, 2 })
  H.ok(t.run(t.e.Worn.takeOff, 1, 'vest'))
  H.eq({ t.inv.uids(1), outside(t, 'a') }, { { 'a' }, 1 })
  for _, p in pairs(t.inv.bag[1]) do H.eq({ p.slot, p.li }, { 'vest', 4 }) end
end)

H.test('an item of an old place gives back what is worn in the new slot', function()
  local t = setup(ALIAS)
  t.inv.give(1, 1, piece('v', 'vest', { li = 9 }))
  H.ok(t.run(t.e.Worn.wear, 1, 1))
  t.inv.give(1, 4, piece('a'))
  H.ok(t.run(t.e.Worn.wear, 1, 4))
  H.eq({ t.worn('A'), t.inv.uids(1) }, { { vest = 'a' }, { 'v' } })
end)

H.test('an item of an old place is not lost when the write fails or nothing can come off', function()
  local t = setup(ALIAS)
  t.inv.give(1, 4, piece('a'))
  t.db.fail.wornReal = true
  H.no(t.run(t.e.Worn.wear, 1, 4))
  H.eq({ t.worn('A'), t.inv.uids(1) }, { {}, { 'a' } })
  H.eq(t.inv.bag[1][4].slot, 'vest')
end)

H.test('the clothing list shows an item of an old place in its new slot', function()
  local t = setup(ALIAS)
  t.inv.give(1, 4, piece('a'))
  t.inv.give(1, 5, piece('b', 'top', { li = 2 }))
  local list = t.run(t.e.Worn.wardrobe, 1).list
  H.eq({ list[1].key, list[1].slot, list[2].key }, { 'vest', 4, 'top' })
end)

H.test('gloves on their way back do not go over a worn decal', function()
  local t = setup()
  t.db.worn.d = { uid = 'd', char = 'A', slot = 'decal', piece = piece('d', 'decal'), parked = false }
  t.db.worn.g = { uid = 'g', char = 'A', piece = piece('g', 'gloves'), parked = true }
  t.login(1)
  H.eq({ t.worn('A'), t.inv.uids(1) }, { { decal = 'd' }, { 'g' } })
end)

H.test('a moved piece whose slot is taken comes back as an item, and waits while there is no room', function()
  local t = setup({ size = 1 })
  t.db.worn.v = { uid = 'v', char = 'A', slot = 'vest', piece = piece('v', 'vest'), parked = false }
  t.db.worn.m = { uid = 'm', char = 'A', piece = piece('m', 'vest', { li = 4 }), parked = true }
  t.inv.give(1, 1, piece('h', 'hat'))
  t.login(1)
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  H.eq({ t.worn('A'), t.inv.uids(1), t.db.worn.m ~= nil }, { { vest = 'v' }, { 'h' }, true })
  t.inv.bag[1] = {}
  t.login(1)
  H.eq({ t.worn('A'), t.inv.uids(1), t.db.worn.m == nil }, { { vest = 'v' }, { 'm' }, true })
end)

local function leave(t)
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
end

local function crashed(opts)
  local t = setup(opts)
  leave(t)
  t.db.worn.b = { uid = 'b', char = 'A', slot = 'top', piece = piece('b'), parked = false }
  t.db.worn.a = { uid = 'a', char = 'A', piece = piece('a', 'top', { li = 2 }), parked = false }
  return t
end

H.test('a crash after a swap with full pockets: the piece that came off waits for room, also over a logout', function()
  local t = crashed({ size = 1 })
  t.inv.give(1, 1, piece('h', 'hat'))
  t.login(1)
  leave(t)
  H.eq({ t.worn('A'), t.inv.uids(1), t.db.worn.a.parked }, { { top = 'b' }, { 'h' }, true })
  t.inv.bag[1] = {}
  t.login(1)
  leave(t)
  H.eq({ t.worn('A'), t.inv.uids(1), t.db.worn.a }, { { top = 'b' }, { 'a' } })
end)

H.test('after a crash, leaving before the inventory or the database answered keeps the piece', function()
  local t = crashed()
  t.inv.loaded = false
  for _, fn in ipairs(t.fw.loaded) do t.e.spawn(fn, 1, 'A') end
  t.e.advance(1000)
  t.fw.chars[1] = nil
  leave(t)
  t.e.advance(60000)
  H.ok(t.db.worn.a)
  t.fw.chars[1] = 'A'
  for _, fn in ipairs(t.fw.loaded) do t.e.spawn(fn, 1, 'A') end
  t.e.advance(60000)
  leave(t)
  H.ok(t.db.worn.a)
  t.inv.loaded, t.db.fail.wornDrop, t.db.fail.wornAdd = true, true, true
  t.login(1)
  leave(t)
  H.ok(t.db.worn.a)
  t.db.fail.wornDrop, t.db.fail.wornAdd = nil, nil
  t.login(1)
  H.eq({ t.worn('A'), t.inv.uids(1), t.db.worn.a }, { { top = 'b' }, { 'a' } })
end)

H.test('a piece taken off after a slow start still leaves with its row', function()
  local t = crashed()
  t.db.worn.b = nil
  t.inv.loaded = false
  t.inv.give(1, 3, piece('a', 'top', { li = 2 }))
  for _, fn in ipairs(t.fw.loaded) do t.e.spawn(fn, 1, 'A') end
  t.e.advance(60000)
  t.inv.loaded = true
  H.ok(t.run(t.e.Worn.wear, 1, 3))
  H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
  leave(t)
  H.eq({ t.inv.uids(1), t.db.worn.a }, { { 'a' } })
end)

H.test('a piece that went to someone else is kept for them, not for its last wearer', function()
  local t = setup({ wait = 100 })
  t.login(2)
  t.db.worn.a = { uid = 'a', char = 'A', piece = piece('a'), parked = false }
  t.inv.give(2, 1, piece('a'))
  t.e.spawn(t.e.Worn.wear, 2, 1)
  t.e.advance(50)
  t.fw.chars[2] = nil
  for _, fn in ipairs(t.fw.unloaded) do fn(2, 'B') end
  t.e.advance(5000)
  H.eq({ t.db.worn.a.char, t.db.worn.a.parked }, { 'B', true })
end)

H.test('a copy whose wearer leaves does not take the worn piece off its owner', function()
  local t = setup({ wait = 100 })
  t.login(2)
  t.db.worn.a = { uid = 'a', char = 'A', slot = 'top', piece = piece('a'), parked = false }
  t.inv.give(2, 1, piece('a'))
  t.e.spawn(t.e.Worn.wear, 2, 1)
  t.e.advance(50)
  t.fw.chars[2] = nil
  for _, fn in ipairs(t.fw.unloaded) do fn(2, 'B') end
  t.e.advance(5000)
  H.eq({ t.db.worn.a.char, t.db.worn.a.slot, t.db.worn.a.parked }, { 'A', 'top', false })
end)

H.test('what is worn in memory only makes no item', function()
  for _, row in ipairs({ false, { uid = 'a', char = 'B', slot = 'top', parked = false }, { uid = 'a', char = 'A', parked = true } }) do
    local t = setup()
    t.inv.give(1, 1, piece('a'))
    t.run(t.e.Worn.wear, 1, 1)
    t.db.worn.a = row or nil
    H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
    H.eq({ outside(t, 'a'), next(t.e.Worn.slots(1)) }, { 0 })
  end
end)

H.test('a piece on its way back does not land at another character of the same player', function()
  local t = setup()
  t.db.worn.x = { uid = 'x', char = 'A', piece = piece('x'), parked = true }
  t.db.worn.y = { uid = 'y', char = 'A', slot = 'top', piece = piece('y'), parked = false }
  local run = t.e.DB.run
  t.e.DB.run = function(list)
    t.e.Wait(50)
    t.fw.chars[1] = 'C'
    return run(list)
  end
  for _, fn in ipairs(t.fw.loaded) do t.e.spawn(fn, 1, 'A') end
  t.e.advance(2000)
  H.eq(t.inv.uids(1), {})
  H.eq({ t.db.worn.x.char, t.db.worn.x.parked }, { 'A', true })
end)

H.test('a piece taken off and given away does not come back when the script restarts', function()
  local t = setup()
  t.login(2)
  t.inv.give(1, 1, piece('a'))
  t.run(t.e.Worn.wear, 1, 1)
  t.run(t.e.Worn.takeOff, 1, 'top')
  t.inv.bag[1] = {}
  t.inv.give(2, 1, piece('a'))
  t.db.worn.old = { uid = 'old', char = 'Z', piece = piece('old'), parked = false }
  t.e.fire('onResourceStop', '', 'another')
  H.ok(t.db.worn.a)
  t.e.fire('onResourceStop', '', 'purefx_wardrobe')
  t.login(1)
  H.eq({ t.worn('A'), outside(t, 'a') }, { {}, 1 })
  H.ok(t.db.worn.old, 'the row of a character who was not on is left')
end)

H.test('a new piece never goes into pockets that cannot carry it', function()
  local t = setup()
  t.run(t.e.Worn.wearNew, 1, piece('a'))
  t.inv.fail.carry = true
  H.no(t.run(t.e.Worn.wearNew, 1, piece('b')))
  H.no(t.run(t.e.Worn.give, 1, piece('c'), false))
  t.model(FEMALE)
  H.no(t.run(t.e.Worn.wearNew, 1, piece('d')))
  H.eq({ t.worn('A'), t.inv.uids(1) }, { { top = 'a' }, {} })
end)

H.test('a player who is down cannot wear by using the item', function()
  local t = setup()
  t.inv.give(1, 3, piece('a'))
  t.fw.down = 1
  H.no(t.run(t.inv.used, 1, 3))
  H.eq({ t.worn('A'), outside(t, 'a') }, { {}, 1 })
end)

local function open()
  local t = setup({ sealed = false })
  t.login(2)
  function t.made(uid, over)
    local p = piece(uid, 'top', over)
    p.stamp = t.e.Records.stamp()
    H.ok(t.run(t.e.Records.save, { p }))
    return p
  end
  function t.copy(p, over)
    local out = {}
    for k, v in pairs(p) do out[k] = v end
    for k, v in pairs(over or {}) do out[k] = v end
    return out
  end
  return t
end

H.test('record: a real piece is worn, comes off and is worn again, also by someone else', function()
  local t = open()
  t.inv.give(1, 1, t.made('real1', { li = 7 }))
  for _ = 1, 3 do
    H.ok(t.run(t.e.Worn.wear, 1, 1))
    H.eq({ t.worn('A'), t.db.worn.real1.piece.li }, { { top = 'real1' }, 7 })
    H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
  end
  t.inv.give(2, 1, t.inv.bag[1][1])
  t.inv.bag[1] = {}
  H.ok(t.run(t.e.Worn.wear, 2, 1))
  H.eq(t.worn('B'), { top = 'real1' })
end)

H.test('record: an item with a made-up id is refused, stays in the pocket and changes nothing', function()
  local t = open()
  for i, uid in ipairs({ 'forged0000000001', '', 'a b', ('x'):rep(5000), "x' OR 1=1", 'ABC\n' }) do
    t.inv.bag[1] = {}
    t.inv.give(1, 1, piece(uid, 'top', { stamp = 'x', li = 9 }))
    H.eq({ t.run(t.e.Worn.wear, 1, 1) }, { false, 'fake' }, 'case ' .. i)
    H.eq({ t.worn('A'), #t.inv.uids(1), t.lastNotice() }, { {}, 1, 'wear_fake' }, 'case ' .. i)
  end
  H.eq({ next(t.db.made), next(t.db.worn) }, {})
end)

H.test('record: a real id with another look never puts that look on', function()
  local t = open()
  local hat = t.made('cheap', { li = 2 })
  t.inv.give(1, 1, t.copy(hat, { slot = 'top', li = 99, coll = 'police', tex = 3, label = 'Police', g = 'm', shirt = 'bu', image = 'https://evil.example/x.png' }))
  H.ok(t.run(t.e.Worn.wear, 1, 1))
  local p = t.db.worn.cheap.piece
  H.eq({ p.coll, p.li, p.tex, p.label, p.shirt, p.image }, { 'pack_m1', 2, 0, 'x' })
  local sent = t.e.sentTo('purefx_wardrobe:worn')
  H.eq({ sent[#sent].args[1].top[1], sent[#sent].args[1].top[2] }, { 'pack_m1', 2 })
  H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
  H.eq({ t.inv.bag[1][1].coll, t.inv.bag[1][1].li }, { 'pack_m1', 2 })
end)

H.test('record: a forged slot or model is the one of the record', function()
  local t = open()
  t.inv.give(1, 1, t.copy(t.made('lady', { g = 'f' }), { g = 'm' }))
  H.eq({ t.run(t.e.Worn.wear, 1, 1) }, { false, 'model' })
  t.inv.give(1, 2, t.copy(t.made('shirt'), { slot = 'wings' }))
  H.ok(t.run(t.e.Worn.wear, 1, 2))
  H.eq(t.worn('A'), { top = 'shirt' })
end)

H.test('record: of many copies of one piece only the first that is worn lives on', function()
  local t = open()
  local real = t.made('gold')
  t.inv.give(1, 1, real)
  t.inv.give(1, 2, t.copy(real))
  t.inv.give(2, 1, t.copy(real))
  H.ok(t.run(t.e.Worn.wear, 1, 1))
  H.eq({ t.run(t.e.Worn.wear, 2, 1) }, { false, 'copy' })
  H.eq(#t.inv.uids(2), 0)
  t.inv.give(2, 1, t.copy(real))
  H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
  H.eq({ t.run(t.e.Worn.wear, 2, 1) }, { false, 'fake' })
  H.eq({ t.run(t.e.Worn.wear, 1, 2) }, { false, 'fake' })
  H.ok(t.run(t.e.Worn.wear, 1, 1))
  H.eq({ t.worn('A'), t.worn('B') }, { { top = 'gold' }, {} })
end)

H.test('record: a copy cannot slip in between the check and the write', function()
  local t = setup({ sealed = false, wait = 100 })
  t.login(2)
  local p = piece('gold')
  p.stamp = t.e.Records.stamp()
  t.run(t.e.Records.save, { p })
  local other = piece('gold')
  other.stamp = p.stamp
  t.inv.give(1, 1, p)
  t.inv.give(2, 1, other)
  t.e.spawn(t.e.Worn.wear, 2, 1)
  t.e.advance(50)
  t.db.made.gold.stamp = 'newer'
  t.db.worn.gold = { uid = 'gold', char = 'A', piece = p, parked = false }
  t.e.advance(5000)
  H.eq({ t.worn('B'), t.db.worn.gold and t.db.worn.gold.char }, { {}, 'A' })
end)

H.test('record: an item that changes in the pocket between check and take is not worn', function()
  local t = open()
  local real = t.made('gold')
  t.inv.give(1, 1, real)
  local take = t.inv.impl.take
  t.inv.impl.take = function(src, slot, uid)
    t.inv.bag[1][1] = t.copy(real, { stamp = 'other', li = 99 })
    return take(src, slot, uid)
  end
  H.no(t.run(t.e.Worn.wear, 1, 1))
  H.eq({ t.worn('A'), next(t.db.worn) }, { {} })
end)

H.test('record: leaving while a forged item is checked keeps nothing for later', function()
  local t = setup({ sealed = false })
  t.inv.give(1, 1, piece('forged1', 'top', { stamp = 'x' }))
  local made = t.e.DB.made
  t.e.DB.made = function(...)
    t.e.Wait(100)
    return made(...)
  end
  t.e.spawn(t.e.Worn.wear, 1, 1)
  t.e.advance(50)
  t.fw.chars[1] = nil
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  t.e.advance(5000)
  H.eq({ next(t.db.worn), next(t.db.made) }, {})
end)

H.test('record: a server crash makes no piece of a player worthless', function()
  for _, stale in ipairs({ true, false }) do
    local t = open()
    local old = t.made('gold')
    t.inv.give(1, 1, old)
    t.run(t.e.Worn.wear, 1, 1)
    t.run(t.e.Worn.takeOff, 1, 'top')
    t.inv.bag[1] = {}
    if stale then t.inv.give(1, 1, old) end
    t.login(1)
    H.eq({ t.worn('A'), #t.inv.uids(1) }, { { top = 'gold' }, 0 }, tostring(stale))
    H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
    H.ok(t.run(t.e.Worn.wear, 1, 1))
  end
end)

H.test('record: a worn piece from before the records comes off as a real one', function()
  local t = open()
  t.db.worn.old = { uid = 'old', char = 'A', slot = 'top', piece = piece('old'), parked = false }
  t.db.worn.wait = { uid = 'wait', char = 'A', piece = piece('wait'), parked = true }
  t.login(1)
  H.eq(t.inv.uids(1), { 'wait' })
  H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
  for slot in pairs(t.inv.bag[1]) do
    H.ok(t.run(t.e.Worn.wear, 1, slot))
    H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
  end
end)

H.test('record: where clients cannot write items, an old item is put on record when it is worn', function()
  local t = setup()
  t.inv.give(1, 1, piece('old', 'top', { li = 6 }))
  H.ok(t.run(t.e.Worn.wear, 1, 1))
  H.eq({ t.db.made.old.piece.li, t.worn('A') }, { 6, { top = 'old' } })
  t.inv.give(1, 2, piece('junk', 'wings'))
  H.eq({ t.run(t.e.Worn.wear, 1, 2) }, { false, 'fake' })
  H.eq(t.db.made.junk, nil)
end)

H.test('record: an item taken for good is off the record, and a copy is not taken in its place', function()
  local t = open()
  local real = t.made('gold')
  t.inv.give(1, 1, t.copy(real, { stamp = 'copy' }))
  t.inv.give(1, 2, real)
  H.eq(t.run(t.e.Worn.remove, 1, 'gold').stamp, real.stamp)
  H.eq({ t.db.made.gold, t.inv.bag[1][2], t.inv.bag[1][1] ~= nil }, { nil, nil, true })
  H.eq({ t.run(t.e.Worn.wear, 1, 1) }, { false, 'fake' })
  t.inv.give(1, 5, t.made('worn1'))
  H.ok(t.run(t.e.Worn.wear, 1, 5))
  H.ok(t.run(t.e.Worn.remove, 1, 'worn1'))
  H.eq({ t.db.made.worn1, t.db.worn.worn1 }, {})
end)

H.test('record: a broken item in the pocket breaks no screen and sends no address', function()
  local t = open()
  local real = t.made('ok', { image = 'nui://x' })
  t.inv.give(1, 1, t.copy(real, { image = 'https://evil.example/x.png', label = ('A'):rep(5000), description = {} }))
  t.inv.give(1, 2, { uid = 'x', slot = 'top', g = 'm', coll = {}, li = 'a', tex = 1 })
  t.inv.give(1, 3, { uid = 'y', slot = {}, g = 5 })
  local list = t.ui.call('wardrobe', 1).list
  H.eq(#list, 1)
  H.ok(list[1].img:find('^nui://purefx_wardrobe/') and list[1].label == 'Tops' and list[1].desc == nil, list[1].label)
end)

H.test('record: a write that fails takes nothing away', function()
  local t = open()
  t.inv.give(1, 1, t.made('gold'))
  H.ok(t.run(t.e.Worn.wear, 1, 1))
  t.db.fail.madePut = true
  H.no(t.run(t.e.Worn.takeOff, 1, 'top'))
  H.eq({ t.worn('A'), #t.inv.uids(1) }, { { top = 'gold' }, 0 })
  t.db.fail.madePut = nil
  H.ok(t.run(t.e.Worn.takeOff, 1, 'top'))
  H.ok(t.run(t.e.Worn.wear, 1, 1))
end)

H.test('record: an id that does not fit the table is never put on record', function()
  local t = setup()
  t.inv.give(1, 1, piece(('a'):rep(17)))
  H.eq({ t.run(t.e.Worn.wear, 1, 1) }, { false, 'fake' })
  H.eq(next(t.db.made), nil)
end)

H.test('record: an id in other letters is not the one on record, though a database may say so', function()
  local t = open()
  local real = t.made('gold')
  t.e.DB.made = function() return { uid = 'gold', stamp = real.stamp, piece = real } end
  t.inv.give(1, 1, t.copy(real, { uid = 'GOLD' }))
  H.eq({ t.run(t.e.Worn.wear, 1, 1) }, { false, 'fake' })
  H.eq(t.worn('A'), {})
end)

H.test('outfit: owned pieces go on from the pockets, slots the outfit leaves empty come off, missing ones are named', function()
  local t = setup()
  t.inv.give(1, 3, piece('h', 'hat', { coll = '', li = 5 }))
  H.ok(t.run(t.e.Worn.wear, 1, 3))
  t.inv.give(1, 4, piece('a'))
  t.inv.give(1, 5, piece('b', 'pants', { coll = '', li = 25 }))
  local missing = t.run(t.e.Worn.wearOutfit, 1, { top = { 'pack_m1', 1, 0 }, pants = { '', 25, 0 }, shoes = { '', 9, 0 } })
  H.eq(missing, { 'shoes' })
  H.eq(t.worn('A'), { top = 'a', pants = 'b' })
  H.eq(outside(t, 'h'), 1)
end)

H.test('outfit: a piece of another colour is not the same piece, and a worn match stays on', function()
  local t = setup()
  t.inv.give(1, 4, piece('a'))
  H.ok(t.run(t.e.Worn.wear, 1, 4))
  t.inv.give(1, 5, piece('b', 'pants', { coll = '', li = 25, tex = 2 }))
  H.eq(t.run(t.e.Worn.wearOutfit, 1, { top = { 'PACK_M1', 1, 0 }, pants = { '', 25, 0 } }), { 'pants' })
  H.eq(t.worn('A'), { top = 'a' })
end)

H.test('outfit: with clothing items off a missing piece goes on free, as in illenium', function()
  local t = setup()
  t.e.Config.Items = false
  t.e.Store = { mint = function(p) p.uid, p.stamp = 'new1', 's' return p end }
  H.eq(t.run(t.e.Worn.wearOutfit, 1, { shoes = { '', 9, 0 } }), {})
  H.eq(t.worn('A'), { shoes = 'new1' })
end)

H.test('outfit: with clothing items off a saved outfit with an old place still wears it', function()
  local t = setup(ALIAS)
  t.e.Config.Items = false
  t.e.Store = { mint = function(p) p.uid, p.stamp = 'new1', 's' return p end }
  H.eq(t.run(t.e.Worn.wearOutfit, 1, { top = { 'pack_m1', 1, 0 } }), {})
  H.eq(t.worn('A'), { top = 'new1' })
end)
