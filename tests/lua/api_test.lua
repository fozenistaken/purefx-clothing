local H = require('harness')
local F = require('fakes')
local W = require('pedworld')

local FILES = {
  ['data/script_data.json'] = '{"pieces":{"m:pack_m1:11:8":{"job":"police"},"m:pack_m1:11:9":{"price":40,"label":"Racer","colours":{"1":{"hidden":true},"2":{"price":70}}},"m:pack_m1:11:6":{"hidden":true},"m:pack_m1:11:5":{"removed":true}}}',
  ['data/match_m.json'] = '{"hide":{"11":["pack_m1:4"]}}',
}
for _, f in ipairs({ 'match_f', 'gloves_m', 'gear_m', 'handless_m', 'items' }) do FILES['data/' .. f .. '.json'] = '{}' end

local function setup(config)
  local pos = H.vec(0, 0, 0)
  local e = H.new({ files = FILES, globals = { GetPlayerPed = function(s) return s end, GetEntityModel = function() return H.joaat('mp_m_freemode_01') end, GetEntityCoords = function() return pos end } })
  e.load('config.lua')
  e.Config.Stores = { { coords = H.vec(0, 0, 0), radius = 3.0 } }
  e.Config.Rooms = { { job = 'police', coords = H.vec(50, 0, 0), radius = 2.0 } }
  if config then config(e.Config) end
  for _, f in ipairs({ 'locale', 'pieces', 'live' }) do e.load('shared/' .. f .. '.lua') end
  e.load('server/guard.lua')
  local t = { e = e, db = F.db(e), inv = F.inventory(e), fw = F.framework(e), ui = F.ui(e) }
  e.Bridge = { framework = t.fw.impl, inventory = t.inv.impl, ui = t.ui.impl, names = { framework = 'qbox' }, onReady = function(fn) fn() end }
  for _, f in ipairs({ 'live', 'records', 'worn', 'prices', 'store', 'starter', 'rooms', 'pack', 'api' }) do e.load('server/' .. f .. '.lua') end
  e.Remap = { status = function() return { files = {}, done = {} } end }
  e.invoker = 'my_script'
  function t.move(x) pos = H.vec(x, 0, 0) end
  function t.x(name, ...)
    local r = e.spawn(e.ownExports[name], ...)
    e.advance(5000)
    return table.unpack(r.values, 1, r.values.n)
  end
  function t.on(what, fn) e.AddEventHandler('purefx_wardrobe:' .. what, fn) end
  function t.pushed(kind) return #e.sentTo('purefx_wardrobe:live') > 0 and e.sentTo('purefx_wardrobe:live')[#e.sentTo('purefx_wardrobe:live')].args[1] == kind end
  t.fw.money[1] = { cash = 1000, bank = 500 }
  for _, fn in ipairs(t.fw.loaded) do e.spawn(fn, 1, 'A') end
  e.advance(2000)
  return t
end

local TOP = { g = 'm', cat = 'tops', coll = 'pack_m1', li = 1, tex = 0 }
local function top(li, over)
  local p = { g = 'm', cat = 'tops', coll = 'pack_m1', li = li, tex = 0 }
  for k, v in pairs(over or {}) do p[k] = v end
  return p
end
local function buyTop(li) return { cat = 'tops', coll = 'pack_m1', li = li, tex = 0 } end
local function wornTop(t) return t.x('getWorn', 1).top end

H.test('api: version, slots, categories, status', function()
  local t = setup()
  H.eq(t.x('apiVersion'), 1)
  H.eq({ #t.x('getSlots'), #t.x('getCategories') }, { 14, 15 })
  local s = t.x('getStatus')
  H.eq({ s.version, s.open, s.bridges.framework }, { 1, true, 'qbox' })
end)

H.test('api: what a piece is, by category or by key', function()
  local t = setup()
  local p = t.x('getPiece', top(9))
  H.eq({ p.label, p.slot, p.price, p.hidden, p.key, p.colours['2'].price }, { 'Racer', 'top', 40, false, 'm:pack_m1:11:9', 70 })
  H.eq(t.x('getPiece', { key = 'm:pack_m1:11:9', tex = 2 }).price, 70)
  H.eq(t.x('getPiece', { key = 'm:pack_m1:11:9', tex = 1 }).hidden, true)
  H.eq(t.x('getPiece', { key = 'm:base:p0:3' }).cat, 'hats')
  H.eq(t.x('getPiece', top(8)).job, 'police')
  for _, bad in ipairs({ 5, {}, { key = 'x' }, top(-1), top(1.5), { g = 'x', cat = 'tops', coll = '', li = 1 }, { g = 'm', cat = 'nope', coll = '', li = 1 }, { g = 'm', cat = 'tops', coll = 'a b', li = 1 } }) do
    H.eq(t.x('getPiece', bad), nil)
  end
end)

H.test('api: give as an item and worn, take back', function()
  local t = setup()
  local uid = t.x('give', 1, TOP)
  H.eq(t.inv.uids(1), { uid })
  H.eq(t.x('getClothes', 1)[1].piece.uid, uid)
  local two = t.x('give', 1, top(2), true)
  H.eq(wornTop(t).uid, two)
  H.eq(t.x('take', 1, two).li, 2)
  H.eq(wornTop(t), nil)
  H.eq(t.db.worn[two], nil)
  H.eq(t.x('take', 1, uid).uid, uid)
  H.eq(t.inv.uids(1), {})
  H.eq({ t.x('take', 1, uid) }, { false, 'piece' })
  H.eq({ t.x('take', 1, 7) }, { false, 'piece' })
end)

H.test('api: give refuses hidden pieces, unknown players and a full pocket, and allows job pieces', function()
  local t = setup()
  H.eq({ t.x('give', 1, top(6)) }, { false, 'piece' })
  H.eq({ t.x('give', 9, TOP) }, { false, 'player' })
  H.eq({ t.x('give', 'x', TOP) }, { false, 'player' })
  H.ok(t.x('give', 1, top(8)))
  t.inv.fail.add = true
  H.eq({ t.x('give', 1, TOP) }, { false, 'full' })
end)

H.test('api: what is read is a copy', function()
  local t = setup()
  t.x('give', 1, TOP, true)
  t.x('getWorn', 1).top.li = 99
  H.eq(wornTop(t).li, 1)
  t.x('getSlots')[1].key = 'x'
  H.eq(t.x('getSlots')[1].key, 'hat')
end)

H.test('api: by = a player needs that player to be an admin', function()
  local t = setup()
  for _, by in ipairs({ 1, 99, '1', 1.5, {} }) do
    H.eq({ t.x('setPrice', TOP, 5, { by = by }) }, { false, 'not_allowed' }, tostring(by))
  end
  H.eq(next(t.db.prices), nil)
  t.fw.admins[1] = true
  H.ok(t.x('setPrice', TOP, 5, { by = 1 }))
  H.eq(t.db.audit[1].who, 'Player 1 (A)')
  H.ok(t.x('setPrice', TOP, 6))
  H.eq(t.db.audit[2].who, 'script my_script')
end)

H.test('api: changes wait until the script is open', function()
  local t = setup()
  t.e.Bridge.closed = true
  H.eq({ t.x('setPrice', TOP, 5) }, { false, 'not_now' })
  H.eq({ t.x('give', 1, TOP) }, { false, 'not_now' })
  H.ok(t.x('getPiece', TOP))
end)

H.test('api: prices of a piece, a colour and a category, and back', function()
  local t = setup()
  t.x('setPrice', { g = 'm', category = 'tops' }, 30)
  H.eq(t.x('getPrice', TOP), 30)
  t.x('setPrice', top(1, { tex = false }), 50)
  H.eq(t.x('getPrice', top(1, { tex = 3 })), 50)
  t.x('setPrice', top(1, { tex = 3 }), 60)
  H.eq({ t.x('getPrice', top(1, { tex = 3 })), t.x('getPrice', TOP) }, { 60, 50 })
  t.x('setPrice', top(1, { tex = 3 }), nil)
  H.eq(t.x('getPrice', top(1, { tex = 3 })), 50)
  for _, bad in ipairs({ -1, 1.5, '5', 10000001 }) do H.eq({ t.x('setPrice', TOP, bad) }, { false, 'value' }) end
  H.eq({ t.x('setPrice', { g = 'm', category = 'nope' }, 5) }, { false, 'piece' })
end)

H.test('api: a sale lowers what is paid and shown, the larger one counts, it ends', function()
  local t = setup()
  H.ok(t.x('setSale', 'all', 10))
  H.ok(t.x('setSale', 'tops', 25, 2))
  H.eq(t.x('getPrice', top(9)), 30)
  H.eq(t.ui.call('prices', 1).sale, { all = 10, tops = 25 })
  H.ok(t.ui.call('buy', 1, { buyTop(9) }, 'cash', false))
  H.eq(t.fw.money[1].cash, 970)
  t.x('setSale', 'all', 50)
  H.eq(t.x('getPrice', top(9)), 20)
  t.x('setSale', 'all', 10)
  t.e.Live.put('sale', 'tops', { percent = 25, ends = os.time() - 1 })
  H.eq(t.x('getPrice', top(9)), 36)
  H.ok(t.x('setSale', 'all', nil))
  H.eq(t.x('getPrice', top(9)), 40)
  for _, bad in ipairs({ 101, -5, 2.5, 'x' }) do H.eq({ t.x('setSale', 'all', bad) }, { false, 'value' }) end
  H.eq({ t.x('setSale', 'all', 10, 99999) }, { false, 'value' })
  H.eq({ t.x('setSale', 'nope', 10) }, { false, 'category' })
end)

H.test('api: hiding takes a piece out of the stores at once, showing brings back what the app hid', function()
  local t = setup()
  H.ok(t.x('setPiece', TOP, { hidden = true }))
  H.ok(t.pushed('piece'))
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'basket' })
  H.eq({ t.ui.call('buy', 1, { buyTop(6) }, 'cash', false) }, { false, 'basket' })
  H.eq({ t.ui.call('buy', 1, { buyTop(4) }, 'cash', false) }, { false, 'basket' })
  t.x('setPiece', top(6), { hidden = false })
  t.x('setPiece', top(4), { hidden = false })
  H.ok(t.ui.call('buy', 1, { buyTop(6), buyTop(4) }, 'cash', false))
  H.eq(t.e.Pieces.listed('m', '11').hide, { ['male_apt01:0'] = true, ['pack_m1:1'] = true, ['pack_m1:5'] = true })
  t.x('setPiece', top(5), { hidden = false })
  H.eq({ t.ui.call('buy', 1, { buyTop(5) }, 'cash', false) }, { false, 'basket' })
  t.x('resetPiece', TOP)
  H.ok(t.ui.call('buy', 1, { buyTop(1) }, 'cash', false))
  t.x('resetPiece', top(6))
  H.eq({ t.ui.call('buy', 1, { buyTop(6) }, 'cash', false) }, { false, 'basket' })
end)

H.test('api: job, label, text, weight and colours of a piece', function()
  local t = setup()
  t.x('setPiece', top(8), { job = false })
  H.ok(t.ui.call('buy', 1, { buyTop(8) }, 'cash', false))
  t.x('setPiece', TOP, { job = 'fire' })
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'basket' })
  t.x('setPiece', top(9), { label = 'Night racer', description = 'warm', weight = 900 })
  t.x('setPiece', top(9), { colours = { [1] = { hidden = false }, ['3'] = { hidden = true } } })
  local p = t.x('getPiece', top(9))
  H.eq({ p.label, p.changes.weight, p.price }, { 'Night racer', 900, 40 })
  local uid = t.x('give', 1, top(9, { tex = 1 }))
  local item
  for _, x in ipairs(t.x('getClothes', 1)) do if x.piece.uid == uid then item = x.piece end end
  H.eq({ item.label, item.description, item.weight }, { 'Night racer', 'warm', 900 })
  H.eq({ t.x('give', 1, top(9, { tex = 3 })) }, { false, 'piece' })
  H.eq(t.e.Pieces.liveNames('m'), { ['m:pack_m1:11:9'] = 'Night racer' })
  for _, bad in ipairs({ { hidden = 1 }, { label = '' }, { label = ('x'):rep(61) }, { weight = -1 }, { job = 'a b' }, { colours = { [99] = { hidden = true } } }, { price = 5 }, { nope = 1 }, {}, 5 }) do
    H.eq({ t.x('setPiece', TOP, bad) }, { false, 'value' })
  end
end)

H.test('api: a change is saved, survives a restart and is not half done when saving fails', function()
  local t = setup()
  t.x('setPiece', TOP, { hidden = true })
  H.eq(t.db.live.piece['m:pack_m1:11:1'].hidden, true)
  t.e.Live.putAll({})
  H.no(t.e.Pieces.hidden('m', '11', 'pack_m1', 1, 0))
  t.e.Live.load()
  H.ok(t.e.Pieces.hidden('m', '11', 'pack_m1', 1, 0))
  t.db.fail.live = true
  H.no(t.x('setPiece', top(2), { hidden = true }))
  H.no(t.e.Pieces.hidden('m', '11', 'pack_m1', 2, 0))
end)

H.test('api: stores made, moved, removed and put back while the server runs', function()
  local t = setup()
  t.move(200)
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'far' })
  local id = t.x('setStore', nil, { coords = H.vec(200, 0, 0), radius = 4, label = 'Night store' })
  H.ok(id)
  H.ok(t.pushed('store'))
  H.ok(t.ui.call('buy', 1, { buyTop(1) }, 'cash', false))
  H.eq(#t.x('getStores'), 2)
  H.eq(t.x('setStore', id, { coords = { x = 300, y = 0, z = 0 } }), id)
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'far' })
  H.ok(t.x('removeStore', id))
  H.eq(#t.x('getStores'), 1)
  local own = t.x('getStores')[1].id
  H.ok(t.x('removeStore', own))
  H.eq(#t.x('getStores'), 0)
  t.move(0)
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'far' })
  H.ok(t.x('resetStore', own))
  H.ok(t.ui.call('buy', 1, { buyTop(1) }, 'cash', false))
  for _, bad in ipairs({ {}, 5, { coords = { x = 1, y = 2 } }, { coords = { x = 0 / 0, y = 0, z = 0 } }, { coords = { x = 99999, y = 0, z = 0 } }, { coords = { x = 1, y = 2, z = 3 }, radius = 50 },
    { coords = { x = 1, y = 2, z = 3 }, label = ('x'):rep(41) } }) do
    H.eq({ t.x('setStore', nil, bad) }, { false, 'value' })
  end
  H.eq({ t.x('setStore', 'store:nope', { coords = { x = 1, y = 2, z = 3 } }) }, { false, 'id' })
  H.eq({ t.x('removeStore', 'nope') }, { false, 'id' })
end)

H.test('api: a store of a script goes when that script stops, and is never saved', function()
  local t = setup()
  H.eq(t.x('registerStore', 'club', { coords = { x = 80, y = 0, z = 0 } }), 'script:my_script:club')
  H.eq(#t.x('getStores'), 2)
  H.eq(t.db.live.store, nil)
  H.eq({ t.x('removeStore', 'script:my_script:club') }, { false, 'id' })
  H.eq({ t.x('setStore', 'script:my_script:club', { coords = { x = 1, y = 2, z = 3 } }) }, { false, 'id' })
  t.e.fire('onResourceStop', '', 'other')
  H.eq(#t.x('getStores'), 2)
  t.e.fire('onResourceStop', '', 'my_script')
  H.eq(#t.x('getStores'), 1)
  t.x('registerStore', 'club', { coords = { x = 80, y = 0, z = 0 } })
  H.ok(t.x('unregisterStore', 'club'))
  H.eq(#t.x('getStores'), 1)
  H.eq({ t.x('registerStore', 'a b', { coords = { x = 1, y = 2, z = 3 } }) }, { false, 'value' })
end)

H.test('api: changing rooms made while the server runs', function()
  local t = setup()
  t.fw.jobs[1] = { name = 'ambulance', grade = 1, onDuty = true }
  H.eq(select(2, t.ui.call('room', 1)), 'room_wrong_job')
  H.ok(t.x('setRoom', nil, { job = 'ambulance', coords = { x = 0, y = 0, z = 0 }, minGrade = 1, onDutyOnly = true }))
  H.ok(t.ui.call('room', 1).outfits)
  H.eq({ t.x('setRoom', nil, { job = 'a b', coords = { x = 0, y = 0, z = 0 } }) }, { false, 'value' })
  H.eq({ t.x('setRoom', nil, { job = 'fire', coords = { x = 0, y = 0, z = 0 }, minGrade = -1 }) }, { false, 'value' })
end)

H.test('api: settings change at once and go back', function()
  local t = setup()
  H.ok(t.x('setSetting', 'defaultPrice', 77))
  H.eq(t.x('getPrice', TOP), 77)
  H.ok(t.x('setSetting', 'starterRequired', { 'top' }))
  H.eq(t.x('getSettings').starterRequired, { 'top' })
  H.ok(t.x('resetSetting', 'defaultPrice'))
  H.eq(t.x('getPrice', TOP), 100)
  H.ok(t.x('setSetting', 'jobGroups', { police = { 'sheriff' } }))
  H.eq(t.e.Pieces.groupsOf('sheriff'), { police = true })
  for _, bad in ipairs({ { 'defaultPrice', -1 }, { 'starterEnabled', 1 }, { 'starterRequired', { 'nope' } }, { 'itemWeight', 1.5 }, { 'jobGroups', { police = 'x' } }, { 'nope', 1 }, { 5, 5 } }) do
    H.eq({ t.x('setSetting', bad[1], bad[2]) }, { false, 'value' })
  end
end)

H.test('api: a handler can stop wearing, taking off, buying and giving', function()
  local t = setup()
  t.inv.give(1, 1, { uid = 'a', g = 'm', slot = 'top', coll = 'pack_m1', li = 1, tex = 0 })
  local stop = 'wear'
  for _, what in ipairs({ 'wear', 'takeOff', 'buy', 'give' }) do
    t.on('before:' .. what, function(src) if stop == what and src == 1 then t.e.CancelEvent() end end)
  end
  H.eq({ t.x('wear', 1, 1) }, { false, 'cancelled' })
  H.eq(t.inv.uids(1), { 'a' })
  H.eq(t.ui.notices[#t.ui.notices].key, 'not_allowed')
  stop = 'takeOff'
  H.ok(t.x('wear', 1, 1))
  H.eq({ t.x('takeOff', 1, 'top') }, { false, 'cancelled' })
  H.eq(wornTop(t).uid, 'a')
  t.inv.give(1, 1, { uid = 'b', g = 'm', slot = 'top', coll = 'pack_m1', li = 2, tex = 0 })
  H.eq({ t.x('wear', 1, 1) }, { false, 'cancelled' })
  H.eq({ wornTop(t).uid, t.inv.uids(1) }, { 'a', { 'b' } })
  H.eq({ t.x('takeOffAll', 1) }, { false, 'cancelled' })
  stop = 'buy'
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'cancelled' })
  H.eq(t.fw.money[1].cash, 1000)
  stop = 'give'
  H.eq({ t.x('give', 1, TOP) }, { false, 'cancelled' })
  stop = nil
  H.ok(t.x('takeOff', 1, 'top'))
end)

H.test('api: taking everything off leaves only what a handler keeps on', function()
  local t = setup()
  t.x('give', 1, TOP, true)
  t.x('give', 1, { g = 'm', cat = 'hats', coll = 'pack_m1', li = 1, tex = 0 }, true)
  t.on('before:takeOff', function(_, piece) if piece.slot == 'hat' then t.e.CancelEvent() end end)
  H.eq({ t.x('takeOffAll', 1) }, { false, 'cancelled' })
  local w = t.x('getWorn', 1)
  H.eq({ w.top, w.hat.li }, { nil, 1 })
end)

H.test('api: the events after say what happened, once', function()
  local t = setup()
  local seen = {}
  for _, what in ipairs({ 'wear', 'takeOff', 'buy', 'give' }) do t.on('after:' .. what, function(src) seen[#seen + 1] = what .. src end) end
  t.ui.call('buy', 1, { buyTop(1) }, 'cash', false)
  H.eq(seen, { 'buy1' })
  t.x('wear', 1, 1)
  t.x('takeOff', 1, 'top')
  t.x('give', 1, TOP)
  H.eq(seen, { 'buy1', 'wear1', 'takeOff1', 'give1' })
  t.x('give', 1, top(6))
  t.x('takeOff', 1, 'top')
  H.eq(#seen, 4)
end)

H.test('api: opening from a script: the store may be used far from any store, for a while', function()
  local t = setup()
  t.move(500)
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'far' })
  H.no(t.ui.call('ask', 1, 'store'))
  H.ok(t.x('openStore', 1, 5))
  H.eq(t.e.sentTo('purefx_wardrobe:open')[1].args, { 'store' })
  H.ok(t.ui.call('buy', 1, { buyTop(1) }, 'cash', false))
  t.e.advance(6 * 60000)
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'far' })
  H.eq({ t.x('openStore', 9) }, { false, 'player' })
  H.eq({ t.x('openStore', 1, 9999) }, { false, 'player' })
  t.fw.jobs[1] = { name = 'police', grade = 0, onDuty = true }
  H.eq(select(2, t.ui.call('room', 1)), 'room_wrong_place')
  H.ok(t.x('openRoom', 1))
  H.ok(t.ui.call('room', 1).outfits)
  H.ok(t.x('openScreen', 1))
  H.eq({ t.x('openInventory', 1) }, { false, 'unsupported' })
  local opened
  t.e.Bridge.inventory.open = function(src) opened = src end
  H.ok(t.x('openInventory', 1))
  H.eq(opened, 1)
end)

H.test('api: the permission to shop from afar ends when the character leaves', function()
  local t = setup()
  t.move(500)
  t.x('openStore', 1)
  for _, fn in ipairs(t.fw.unloaded) do fn(1, 'A') end
  H.no(t.e.Store.mayOpen(1))
end)

H.test('api: the admin call is for admins only, as themselves, without the calls of scripts', function()
  local t = setup()
  H.eq({ t.ui.call('admin', 1, 'setPrice', TOP, 5) }, { false, 'not_allowed' })
  for _, name in ipairs({ 'getLog', 'getWorn', 'getStatus', 'give' }) do H.eq({ t.ui.call('admin', 1, name, 2) }, { false, 'not_allowed' }, name) end
  t.fw.admins[1] = true
  H.ok(t.ui.call('admin', 1, 'setPrice', TOP, 5))
  H.eq(t.db.audit[1].who, 'Player 1 (A)')
  H.ok(t.ui.call('admin', 1, 'setPrice', TOP, 5, { by = 99 }))
  H.eq(t.db.audit[2].who, 'Player 1 (A)')
  H.eq({ t.ui.call('admin', 1, 'registerStore', 'x', { coords = { x = 1, y = 2, z = 3 } }) }, { false, 'not_allowed' })
  H.eq({ t.ui.call('admin', 1, 'nope') }, { false, 'not_allowed' })
  H.eq({ t.ui.call('admin', 1, {}) }, { false, 'not_allowed' })
  H.eq(#t.ui.call('admin', 1, 'getLog'), 2)
end)

H.test('api: the log keeps changes, not reads, refusals or a player wearing something', function()
  local t = setup()
  t.x('getPiece', TOP)
  t.x('setPrice', TOP, -1)
  t.x('give', 1, TOP)
  t.x('wear', 1, 1)
  t.x('openScreen', 1)
  H.eq({ #t.db.audit, t.db.audit[1].what }, { 1, 'give' })
end)

H.test('api: a long list of prices is logged short', function()
  local t = setup()
  local keys = {}
  for i = 1, 500 do keys[i] = 'm|pack_m1|jbib|' .. i end
  H.ok(t.x('setPrices', keys, 5))
  H.ok(#t.e.json.encode(t.db.audit[1].detail) < 1000)
  H.eq(t.db.audit[1].detail['1'].count, 500)
end)

H.test('api: the players online with name, character and model', function()
  local t = setup()
  H.eq(t.x('getPlayers'), { { src = 1, name = 'Player 1', char = 'A', g = 'm' }, { src = 2, name = 'Player 2', char = 'B', g = 'm' } })
end)

H.test('api: the prices set in game, as a copy', function()
  local t = setup()
  t.x('setPrice', TOP, 5)
  H.eq(t.x('getPrices'), { ['m|pack_m1|jbib|1|0'] = 5 })
  t.x('getPrices').x = 1
  H.eq(t.x('getPrices').x, nil)
end)

H.test('api: many pieces at once: one save, one message, one log line, all or nothing', function()
  local t = setup()
  local list = {}
  for i = 10, 209 do list[#list + 1] = top(i) end
  local before = #t.e.sent
  H.ok(t.x('setPieces', list, { hidden = true, job = 'fire' }))
  H.eq({ #t.e.sent - before, t.e.sent[#t.e.sent].name, #t.db.audit }, { 1, 'purefx_wardrobe:liveMany', 1 })
  H.eq(t.db.live.piece['m:pack_m1:11:209'], { hidden = true, job = 'fire' })
  H.ok(t.e.Pieces.hidden('m', '11', 'pack_m1', 100, 0))
  H.eq({ t.x('setPieces', { top(1), 5 }, { hidden = true }) }, { false, 'piece' })
  H.eq({ t.x('setPieces', { top(1) }, { nope = true }) }, { false, 'value' })
  H.eq({ t.x('setPieces', {}, { hidden = true }) }, { false, 'piece' })
  for i = 210, 520 do list[#list + 1] = top(i) end
  H.eq({ t.x('setPieces', list, { hidden = true }) }, { false, 'piece' })
  t.db.fail.livePut = true
  H.no(t.x('setPieces', { top(1) }, { hidden = true }))
  H.no(t.e.Pieces.hidden('m', '11', 'pack_m1', 1, 0))
  t.db.fail.livePut = nil
  H.ok(t.x('resetPieces', { top(10), top(11) }))
  H.eq(t.db.live.piece['m:pack_m1:11:10'], nil)
  H.no(t.e.Pieces.hidden('m', '11', 'pack_m1', 10, 0))
  H.ok(t.e.Pieces.hidden('m', '11', 'pack_m1', 12, 0))
end)

H.test('api: a piece not for sale stays out of the stores and the first outfit only', function()
  local t = setup()
  t.x('setPiece', TOP, { notForSale = true })
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'basket' })
  H.eq(select(2, t.ui.call('starter', 1, { buyTop(1), { cat = 'legs', coll = '', li = 1, tex = 0 }, { cat = 'shoes', coll = '', li = 1, tex = 0 } })), 'basket')
  H.no(t.e.Pieces.hidden('m', '11', 'pack_m1', 1, 0))
  H.eq({ t.e.Pieces.listed('m', '11').off, t.e.Pieces.listed('m', '11').hide['pack_m1:1'] }, { { ['pack_m1:1'] = true }, nil })
  t.e.Store.grant(1)
  H.ok(t.ui.call('buy', 1, { buyTop(1) }, 'cash', false, true))
  H.ok(t.x('give', 1, TOP))
  H.ok(t.x('getPiece', TOP).notForSale)
  t.x('setPiece', TOP, { hidden = true })
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false, true) }, { false, 'basket' })
  t.x('setPiece', TOP, { hidden = false, notForSale = false })
  H.ok(t.ui.call('buy', 1, { buyTop(1) }, 'cash', false))
end)

H.test('api: removed stores and rooms can be listed and put back; changed ones are marked', function()
  local t = setup()
  local id = t.x('getStores')[1].id
  H.eq(t.x('getStores')[1].changed, nil)
  t.x('setStore', id, { coords = { x = 1, y = 0, z = 0 } })
  H.ok(t.x('getStores')[1].changed)
  t.x('removeStore', id)
  H.eq({ #t.x('getStores'), #t.x('getStores', true), t.x('getStores', true)[1].removed, t.x('getStores', true)[1].id }, { 0, 1, true, id })
  t.x('resetStore', id)
  H.eq({ #t.x('getStores'), t.x('getStores')[1].changed }, { 1, nil })
  local room = t.x('getRooms')[1].id
  t.x('removeRoom', room)
  H.eq({ #t.x('getRooms'), t.x('getRooms', true)[1].job }, { 0, 'police' })
  local made = t.x('setStore', nil, { coords = { x = 9, y = 0, z = 0 } })
  t.x('registerStore', 'club', { coords = { x = 8, y = 0, z = 0 } })
  local marked = {}
  for _, s in ipairs(t.x('getStores')) do marked[s.id] = s.changed or false end
  H.eq({ marked[made], marked['script:my_script:club'], marked[id] }, { true, false, false })
end)

H.test('api: the log names the player it happened to and the piece', function()
  local t = setup()
  t.fw.admins[2] = true
  local uid = t.x('give', 1, top(9), false, { by = 2 })
  local d = t.db.audit[1].detail
  H.eq({ d.target, d.note }, { { name = 'Player 1', char = 'A' }, { key = 'm:pack_m1:11:9', tex = 0, label = 'Racer' } })
  t.x('take', 1, uid, { by = 2 })
  H.eq({ t.db.audit[2].what, t.db.audit[2].detail.note.label, t.db.audit[2].detail.target.char }, { 'take', 'Racer', 'A' })
end)

H.test('api: an admin who changes another player is logged, also for calls that are not logged by themselves', function()
  local t = setup()
  t.fw.admins[2], t.fw.admins[1] = true, true
  t.x('give', 1, TOP, true)
  t.x('takeOff', 1, 'top')
  t.x('takeOff', 1, 'top', { by = 1 })
  H.eq(#t.db.audit, 1)
  t.x('takeOffAll', 1, { by = 2 })
  H.eq({ #t.db.audit, t.db.audit[2].what, t.db.audit[2].who, t.db.audit[2].detail.target.name }, { 2, 'takeOffAll', 'Player 2 (B)', 'Player 1' })
end)

H.test('api: the free menu is logged', function()
  local t = setup()
  t.e.load('server/admin.lua')
  t.fw.admins[2] = true
  t.e.spawn(t.ui.commands.clothingmenu.fn, 2, { id = 1 })
  t.e.spawn(t.ui.commands.clothingmenu.fn, 0, { id = 1 })
  t.e.spawn(t.ui.commands.clothingmenu.fn, 1, { id = 2 })
  H.eq({ #t.db.audit, t.db.audit[1].who, t.db.audit[1].detail.target.char, t.db.audit[2].who }, { 2, 'Player 2 (B)', 'A', 'console' })
end)

H.test('api: with char, nothing happens to whoever has the server id now', function()
  local t = setup()
  H.eq({ t.x('give', 1, TOP, false, { char = 'B' }) }, { false, 'player' })
  H.eq(t.inv.uids(1), {})
  H.ok(t.x('give', 1, TOP, false, { char = 'A' }))
  t.fw.admins[2] = true
  H.eq({ t.ui.call('admin', 2, 'takeOffAll', 1, { char = 'Z', by = 1 }) }, { false, 'player' })
  H.ok(t.ui.call('admin', 2, 'takeOffAll', 1, { char = 'A', by = 1 }))
  H.eq(t.db.audit[#t.db.audit].who, 'Player 2 (B)')
end)

H.test('api: payment, basket size and the clothes limit change while the server runs', function()
  local t = setup()
  H.ok(t.x('setSetting', 'payWith', { 'bank' }))
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'money' })
  H.ok(t.ui.call('buy', 1, { buyTop(1) }, 'bank', false))
  H.ok(t.x('setSetting', 'maxBasket', 1))
  H.eq({ t.ui.call('buy', 1, { buyTop(1), buyTop(2) }, 'bank', false) }, { false, 'basket' })
  H.ok(t.x('setSetting', 'maxOwned', 7))
  H.eq(t.e.Config.MaxOwned, 7)
  t.x('resetSetting', 'maxOwned')
  H.eq(t.e.Config.MaxOwned, 200)
  for _, bad in ipairs({ { 'payWith', {} }, { 'payWith', { 'cash', 'cash' } }, { 'payWith', { 'gold' } }, { 'payWith', 'cash' }, { 'maxBasket', 0 }, { 'maxBasket', 101 }, { 'maxOwned', 1.5 } }) do
    H.eq({ t.x('setSetting', bad[1], bad[2]) }, { false, 'value' })
  end
end)

H.test('api: the ready uniforms of a job', function()
  local t = setup()
  t.fw.jobs[1] = { name = 'police', grade = 1, onDuty = true }
  t.move(50)
  H.ok(t.x('setSetting', 'roomPresets', { police = { { name = 'Night', model = 'm', pieces = { top = { 'pack_m1', 8, 1 }, undershirt = { '', 15 } } } } }))
  H.eq(t.ui.call('room', 1).presets, { { name = 'Night' } })
  H.eq(t.ui.call('roomPreset', 1, 1).pieces, { ['11'] = { 'pack_m1', 8, 1 }, ['8'] = { '', 15, 0 } })
  local function bad(list) H.eq({ t.x('setSetting', 'roomPresets', { police = { list } }) }, { false, 'value' }) end
  bad({ name = '', model = 'm', pieces = { top = { '', 1, 0 } } })
  bad({ name = 'x', model = 'z', pieces = { top = { '', 1, 0 } } })
  bad({ name = 'x', model = 'm', pieces = {} })
  bad({ name = 'x', model = 'm', pieces = { nope = { '', 1, 0 } } })
  bad({ name = 'x', model = 'm', pieces = { top = { 'a b', 1, 0 } } })
  bad({ name = 'x', model = 'm', pieces = { top = { '', 1, 99 } } })
end)

H.test('api: categories: order, name, off, and back', function()
  local t = setup()
  local first = t.x('getCategories')
  H.ok(t.x('setSetting', 'categories', { { key = 'hats', label = 'Headwear' }, { key = 'tops', off = true } }))
  local now = t.x('getCategories')
  H.eq({ now[1].key, now[1].label, now[2].key, now[2].off, now[3].key, #now }, { 'hats', 'Headwear', 'tops', true, 'gear', #first })
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false) }, { false, 'basket' })
  t.e.Store.grant(1)
  H.eq({ t.ui.call('buy', 1, { buyTop(1) }, 'cash', false, true) }, { false, 'basket' })
  H.ok(t.x('give', 1, TOP))
  H.ok(t.x('setSetting', 'categories', { { key = 'hats' } }))
  local next_ = t.x('getCategories')
  H.eq({ next_[1].label, next_[2].key, next_[2].off }, { 'Hats', 'tops', nil })
  H.ok(t.x('resetSetting', 'categories'))
  H.eq(t.x('getCategories'), first)
  H.ok(t.ui.call('buy', 1, { buyTop(1) }, 'cash', false))
  for _, bad in ipairs({ { { key = 'nope' } }, { { key = 'tops' }, { key = 'tops' } }, { { key = 'tops', label = '' } }, { { key = 'tops', cam = 'moon' } }, { { key = 'tops', off = 1 } }, { 'tops' }, 5 }) do
    H.eq({ t.x('setSetting', 'categories', bad) }, { false, 'value' })
  end
end)

H.test('api: a category that is off is not needed for the first outfit', function()
  local t = setup()
  t.x('setSetting', 'categories', { { key = 'shoes', off = true } })
  H.ok(t.ui.call('starter', 1, { buyTop(1), { cat = 'legs', coll = '', li = 1, tex = 0 } }))
end)

H.test('api: the look of a map marker, per store, per room and for all stores', function()
  local t = setup()
  local look = { sprite = 73, colour = 5, scale = 0.8 }
  local at = { x = 1, y = 2, z = 3 }
  local id = t.x('setStore', nil, { coords = at, blip = look })
  local room = t.x('setRoom', nil, { job = 'police', coords = at, blip = look })
  local by = {}
  for _, s in ipairs(t.x('getStores')) do by[s.id] = s.blip end
  for _, s in ipairs(t.x('getRooms')) do by[s.id] = s.blip end
  H.eq({ by[id], by[room] }, { look, look })
  H.ok(t.x('setStore', id, { coords = at, blip = false }))
  for _, bad in ipairs({ true, 5, {}, { sprite = 0, colour = 1, scale = 1 }, { sprite = 1.5, colour = 1, scale = 1 }, { sprite = 1, colour = 86, scale = 1 }, { sprite = 1, colour = 1, scale = 5 }, { sprite = 1, colour = 1, scale = 0 / 0 } }) do
    H.eq({ t.x('setStore', id, { coords = at, blip = bad }) }, { false, 'value' })
    H.eq({ t.x('setRoom', nil, { job = 'police', coords = at, blip = bad }) }, { false, 'value' })
    H.eq({ t.x('setSetting', 'blip', bad) }, { false, 'value' })
  end
  H.ok(t.x('setSetting', 'blip', look))
  H.eq(t.e.Config.Blip, look)
  H.ok(t.x('setSetting', 'blip', false))
  H.eq(t.e.Config.Blip, false)
  H.ok(t.x('resetSetting', 'blip'))
  H.eq(t.e.Config.Blip, { sprite = 73, colour = 47, scale = 0.7 })
end)

H.test('api: every price change is told to the clients too', function()
  local t = setup()
  t.x('setPrice', TOP, 5)
  local last = t.e.sent[#t.e.sent]
  H.eq({ last.name, last.args[1], last.args[2] }, { 'purefx_wardrobe:live', 'price', 'm|pack_m1|jbib|1|0' })
  t.x('setPrices', { 'm|pack_m1|jbib|1', 'm|pack_m1|jbib|2' }, 5)
  H.eq(t.e.sent[#t.e.sent].args[2], nil)
  local n = #t.e.sent
  t.x('setPrice', TOP, -1)
  H.eq(#t.e.sent, n)
end)

H.test('api: the status says why the script is closed', function()
  local t = setup()
  t.e.Remap.status = function() return { files = {}, done = {}, why = 'move_file', id = '20261210-141500', detail = 'the database refused it' } end
  H.eq(t.x('getStatus').why, nil)
  t.e.Bridge.closed = true
  local s = t.x('getStatus')
  H.eq({ s.open, s.why, s.moves.id, s.moves.detail }, { false, 'move_file', '20261210-141500', 'the database refused it' })
end)

local function client()
  local t = W.new({ files = { 'ped', 'match', 'motion', 'dress', 'camera', 'menu', 'store', 'rooms', 'screen', 'live', 'api' }, config = function(c)
    c.Stores = { { coords = H.vec(0, 0, 0), radius = 3.0 } }
    c.Rooms = {}
  end, data = {} })
  t.answer.room = { outfits = {}, max = 10, presets = {}, groups = {} }
  t.e.callNui('ready')
  return t, t.e
end

H.test('api client: changes from the server rebuild the spots, only the server is listened to', function()
  local t, e = client()
  H.eq(#t.spots, 1)
  e.fire('purefx_wardrobe:live', 5, 'store', 'store:a', { coords = { x = 9, y = 9, z = 9 }, radius = 2.0 })
  H.eq(#t.spots, 1)
  e.fire('purefx_wardrobe:live', 65535, 'store', 'store:a', { coords = { x = 9, y = 9, z = 9 }, radius = 2.0, label = 'New', blip = false })
  H.ok(t.spots[1].removed)
  H.eq({ #t.spots, t.spots[3].label, #t.blips }, { 3, 'New', 1 })
  e.fire('purefx_wardrobe:live', 65535, 'store', 'store:a', nil)
  H.eq(#t.spots, 4)
  e.fire('purefx_wardrobe:live', 65535, 'nope', 'x', {})
end)

H.test('api client: everything is asked for until the server answers', function()
  local t, e = client()
  H.eq(t.called('live'), 1)
  e.advance(3500)
  H.eq(t.called('live'), 2)
  t.answer.live = { store = { ['store:b'] = { coords = { x = 1, y = 1, z = 1 }, radius = 2.0 } } }
  e.advance(3500)
  e.advance(20000)
  H.eq(t.called('live'), 3)
  H.eq(#e.Live.stores(), 2)
end)

H.test('api client: an open panel hears what another admin changed', function()
  local _, e = client()
  local heard = {}
  e.AddEventHandler('purefx_wardrobe:changed', function(kind, id) heard[#heard + 1] = { kind, id } end)
  e.fire('purefx_wardrobe:live', 5, 'piece', 'm:a:11:1', { hidden = true })
  H.eq(#heard, 0)
  e.fire('purefx_wardrobe:live', 65535, 'piece', 'm:a:11:1', { hidden = true })
  e.fire('purefx_wardrobe:live', 65535, 'price', 'm|a|jbib|1')
  e.fire('purefx_wardrobe:liveMany', 65535, 'piece', { ['m:a:11:2'] = { hidden = true } })
  H.eq(heard, { { 'piece', 'm:a:11:1' }, { 'price', 'm|a|jbib|1' }, { 'piece' } })
end)

H.test('api client: markers with an own look; a change of the common look draws them again, the spots stay', function()
  local t, e = client()
  local look = { sprite = 1, colour = 2, scale = 0.5 }
  e.Live.put('store', 'store:a', { coords = { x = 9, y = 9, z = 9 }, radius = 2.0, blip = look })
  H.eq({ t.blips[1].look, t.blips[2].look }, { nil, look })
  local spots, before = #t.spots, t.blips
  e.Live.put('setting', 'blip', { value = look })
  H.eq(#t.spots, spots)
  H.no(t.blips == before)
end)

H.test('api client: a room is on the map only with an own marker and only for its job', function()
  local t, e = client()
  local look = { sprite = 1, colour = 2, scale = 0.5 }
  e.Live.put('room', 'room:a', { job = 'police', coords = { x = 9, y = 9, z = 9 }, radius = 2.0, label = 'Lockers', blip = look })
  e.Live.put('room', 'room:b', { job = 'police', coords = { x = 8, y = 9, z = 9 }, radius = 2.0 })
  H.eq(#t.roomBlips, 0)
  t.job = { name = 'police', grade = 0 }
  for _, fn in ipairs(t.jobs) do fn(t.job) end
  H.eq({ #t.roomBlips, t.roomBlips[1].label, t.roomBlips[1].look }, { 1, 'Lockers', look })
  t.job = { name = 'taxi', grade = 0 }
  for _, fn in ipairs(t.jobs) do fn(t.job) end
  H.eq(#t.roomBlips, 0)
  t.job = { name = 'police', grade = 0 }
  t.all(t.loaded)
  H.eq(#t.roomBlips, 1)
  e.Live.put('room', 'room:b', { job = 'police', coords = { x = 8, y = 9, z = 9 }, radius = 2.0, blip = look })
  H.eq(#t.roomBlips, 2)
  e.Live.put('room', 'room:b', nil)
  H.eq(#t.roomBlips, 1)
end)

H.test('api client: many changes come in one message, only from the server', function()
  local _, e = client()
  e.fire('purefx_wardrobe:liveMany', 5, 'piece', { ['m:pack_m1:11:1'] = { hidden = true } })
  H.no(e.Pieces.hidden('m', '11', 'pack_m1', 1, 0))
  e.fire('purefx_wardrobe:liveMany', 65535, 'piece', { ['m:pack_m1:11:1'] = { hidden = true }, ['m:pack_m1:11:2'] = { hidden = true } })
  H.ok(e.Pieces.hidden('m', '11', 'pack_m1', 1, 0))
  e.fire('purefx_wardrobe:liveMany', 65535, 'piece', { ['m:pack_m1:11:1'] = false })
  H.no(e.Pieces.hidden('m', '11', 'pack_m1', 1, 0))
  H.ok(e.Pieces.hidden('m', '11', 'pack_m1', 2, 0))
end)

local function hiddenIn(e, cat, coll)
  local r
  e.spawn(e.nui.items, { cat = cat }, function(x) r = x end)
  local out = {}
  for _, c in ipairs(r.collections or {}) do
    if c.name:lower() == coll then for _, li in ipairs(c.hidden) do out[li] = true end end
  end
  return out, r
end

H.test('api client: not for sale is out of the store and in the free menu; hidden is out of both', function()
  local t, e = client()
  e.Live.putMany('piece', { ['m:pack_m2:11:1'] = { notForSale = true }, ['m:pack_m2:11:2'] = { hidden = true }, ['m:pack_m3:10:2'] = { hidden = true } })
  t.answer.ask = true
  e.spawn(e.ownExports.openStore)
  local out = hiddenIn(e, 'tops', 'pack_m2')
  H.eq({ out[1], out[2], out[3] }, { true, true, nil })
  local _, gloves = hiddenIn(e, 'gloves', 'x')
  H.eq({ #gloves.items, gloves.items[2].li }, { 2, 4 })
  e.callNui('close')
  e.advance(500)
  e.fire('purefx_wardrobe:adminOpen', 65535)
  out = hiddenIn(e, 'tops', 'pack_m2')
  H.eq({ out[1], out[2] }, { nil, true })
end)

H.test('api client: every piece of a category, hidden and job pieces too', function()
  local t, e = client()
  e.Live.putMany('piece', { ['m:pack_m2:11:1'] = { hidden = true, label = 'Coat' } })
  local by = {}
  for _, x in ipairs(e.ownExports.getPieces('m', 'tops')) do by[x.key] = x end
  H.eq({ by['m:pack_m2:11:1'].hidden, by['m:pack_m2:11:1'].label, by['m:pack_m2:11:1'].colours }, { true, 'Coat', 4 })
  H.eq({ by['m:pack_m1:11:124'].job, by['m:base:11:0'].hidden }, { 'police', false })
  H.eq(#e.ownExports.getPieces('m', 'gloves'), 2)
  for _, x in ipairs(e.ownExports.getPieces('m', 'decals')) do H.no(x.key == 'm:pack_m3:10:2') end
  H.eq(#e.ownExports.getPieces('m', 'gear'), 2)
  H.eq(e.ownExports.getPieces('f', 'tops'), nil)
  H.eq(e.ownExports.getPieces('m', 'nope'), nil)
  H.eq(e.ownExports.getPieces('m', 'tops', 'x'), nil)
  H.ok(#e.ownExports.getPieces('m', 'hats', t.ped.id) > 0)
end)

H.test('api client: a category that is off is not in the menu', function()
  local t, e = client()
  e.Live.putMany('setting', { categories = { value = { { key = 'hats' }, { key = 'tops', off = true } } } })
  t.answer.ask = true
  e.spawn(e.ownExports.openStore)
  local m
  for _, x in ipairs(e.nuiMessages) do if x.action == 'open' then m = x end end
  H.eq(m.cats[1].key, 'hats')
  for _, c in ipairs(m.cats) do H.no(c.key == 'tops') end
end)

H.test('api client: it only asks; the server opens', function()
  local t, e = client()
  t.answer.ask = false
  H.eq({ e.spawn(e.ownExports.openStore).values[1] }, { false })
  t.answer.ask = true
  H.eq(e.spawn(e.ownExports.openStore).values[1], true)
  H.eq(e.ownExports.isOpen(), 'store')
  H.eq(e.spawn(e.ownExports.openStore).values[2], 'not_now')
  e.callNui('close')
  e.advance(500)
  e.fire('purefx_wardrobe:open', 5, 'room')
  H.eq(e.ownExports.isOpen(), nil)
  e.fire('purefx_wardrobe:open', 65535, 'room')
  H.eq(e.ownExports.isOpen(), 'room')
  e.callNui('close')
  e.advance(500)
  e.Creator = { open = true }
  H.eq(e.ownExports.isOpen(), 'creator')
  H.eq({ e.spawn(e.ownExports.openStore).values[2], e.spawn(e.ownExports.openRoom).values[2] }, { 'not_now', 'not_now' })
end)

H.test('api client: a piece with the number of its colours', function()
  local _, e = client()
  local p = e.ownExports.getPiece({ g = 'm', cat = 'tops', coll = 'pack_m1', li = 3 })
  H.eq({ p.slot, p.colourCount }, { 'top', 4 })
  H.eq(e.ownExports.getPiece({ g = 'f', cat = 'tops', coll = 'pack_f1', li = 3 }).colourCount, nil)
  H.eq(e.ownExports.getPiece({ g = 'm', cat = 'tops', coll = 'a b', li = 3 }), nil)
end)

local function near(t)
  local e = t.e
  e.DoesEntityExist = function() return true end
  e.GetPlayerRoutingBucket = function() return 0 end
  return function(src)
    local out = {}
    for _, p in ipairs(t.ui.call('people', src)) do out[p.id] = p.name or false end
    return out
  end
end

H.test('api: the give list shows server ids, and names when the owner sets it so', function()
  local t = setup()
  local list = near(t)
  H.eq(list(1), { [2] = false })
  H.ok(t.x('setSetting', 'giveShows', 'name'))
  H.eq(list(1), { [2] = 'Player 2' })
  H.ok(t.x('setSetting', 'giveShows', 'id'))
  H.eq(list(1), { [2] = false })
  H.ok(t.x('setSetting', 'giveShows', 'name'))
  H.ok(t.x('resetSetting', 'giveShows'))
  H.eq({ list(1), t.x('getSettings').giveShows }, { { [2] = false }, 'id' })
  for _, bad in ipairs({ 'names', '', 1, true, {} }) do H.eq({ t.x('setSetting', 'giveShows', bad) }, { false, 'value' }) end
  H.eq({ t.ui.call('admin', 1, 'setSetting', 'giveShows', 'name') }, { false, 'not_allowed' })
  H.eq(list(1), { [2] = false })
end)

H.test('api: the give list starts as the config says, and an unknown word shows no names', function()
  for word, name in pairs({ name = 'Player 2', id = false, everyone = false }) do
    H.eq(near(setup(function(c) c.GiveShows = word end))(1), { [2] = name }, word)
  end
end)

H.test('api: who knows whom shows one name in one direction', function()
  local t = setup()
  local list = near(t)
  t.fw.chars[3] = 'C'
  H.ok(t.x('registerKnown', 1, 2))
  H.eq({ list(1), list(2), list(3) }, { { [2] = 'Player 2', [3] = false }, { [1] = false, [3] = false }, { [1] = false, [2] = false } })
  H.ok(t.x('registerKnown', 'B', 'A'))
  H.eq(list(2), { [1] = 'Player 1', [3] = false })
  H.ok(t.x('unregisterKnown', 1, 2))
  H.eq({ list(1)[2], list(2)[1] }, { false, 'Player 1' })
  for _, bad in ipairs({ { 1, 1 }, { 1, 99 }, { 1 }, { 1, {} }, { 1, '' }, { 1.5, 2 }, { 1, ('x'):rep(65) }, { 'A', 'A' }, { 0 / 0, 2 } }) do
    H.eq({ t.x('registerKnown', bad[1], bad[2]) }, { false, 'player' })
  end
end)

H.test('api: who knows whom belongs to the characters, not to the server ids', function()
  local t = setup()
  local list = near(t)
  t.x('registerKnown', 1, 2)
  t.fw.chars[2] = 'Z'
  H.eq(list(1), { [2] = false })
  t.fw.chars[2] = 'B'
  H.eq(list(1), { [2] = 'Player 2' })
  t.fw.chars[1] = 'Y'
  H.eq(list(1), { [2] = false })
end)

H.test('api: who knows whom goes with the script that said it', function()
  local t = setup()
  local list = near(t)
  t.x('registerKnown', 1, 2)
  t.e.invoker = 'another'
  t.x('registerKnown', 1, 2)
  t.x('unregisterKnown', 1, 2)
  H.eq(list(1), { [2] = 'Player 2' }, 'one script does not take away what another said')
  t.x('registerKnown', 1, 2)
  t.e.fire('onResourceStop', '', 'my_script')
  H.eq(list(1), { [2] = 'Player 2' })
  t.e.fire('onResourceStop', '', 'another')
  H.eq(list(1), { [2] = false })
end)

H.test('api: no client can say who knows whom, not even an admin', function()
  local t = setup()
  local list = near(t)
  t.fw.admins[1] = true
  for _, name in ipairs({ 'registerKnown', 'unregisterKnown' }) do H.eq({ t.ui.call('admin', 1, name, 1, 2) }, { false, 'not_allowed' }, name) end
  H.eq(list(1), { [2] = false })
  H.eq(#t.db.audit, 0)
end)
