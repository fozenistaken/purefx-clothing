local H = require('harness')
local W = require('pedworld')

local FILES = { 'ped', 'match', 'motion', 'dress', 'camera', 'menu', 'creator', 'store', 'rooms' }

local function new(config)
  local t = W.new({ files = FILES, config = function(c)
    c.Stores = { { coords = H.vec(0, 0, 0), radius = 3.0, label = 'Binco' }, { coords = H.vec(9, 0, 0), radius = 3.0 } }
    c.Rooms = { { job = 'police', coords = H.vec(5, 0, 0), radius = 2.0 } }
    if config then config(c) end
  end })
  t.answer.room = { outfits = {}, max = 10, presets = {}, groups = { police = true } }
  t.job = { name = 'police', grade = 1, onDuty = true }
  t.e.callNui('ready')
  return t, t.ped, t.e
end

local function nui(t, n, d)
  local r
  t.e.spawn(t.e.nui[n], d or {}, function(x) r = x end)
  t.e.advance(400)
  return r
end

local function lastMessage(t, action)
  for i = #t.e.nuiMessages, 1, -1 do
    if t.e.nuiMessages[i].action == action then return t.e.nuiMessages[i] end
  end
end

local function openStore(t)
  t.e.spawn(t.spots[1].onUse)
  return lastMessage(t, 'open')
end

local function openRoom(t)
  t.e.spawn(t.spots[#t.spots].onUse)
  return lastMessage(t, 'open')
end

local function shown(r)
  local out = {}
  for _, c in ipairs(r.collections or {}) do
    local hid = {}
    for _, l in ipairs(c.hidden) do hid[l] = true end
    for li = 0, c.count - 1 do if not hid[li] then out[#out + 1] = c.name:lower() .. ':' .. li end end
  end
  table.sort(out)
  return out
end

local function has(list, k)
  for _, x in ipairs(list) do if x == k then return true end end
  return false
end

H.test('stores get a prompt and a marker, rooms a prompt', function()
  local t = new()
  H.eq({ #t.spots, #t.blips }, { 3, 2 })
  H.eq({ t.spots[1].label, t.spots[2].label, t.spots[3].label }, { 'Binco', 'Clothing store', 'Changing room' })
end)

H.test('the store opens in the picked layout with the money, the changing room without one', function()
  local t = W.new({ files = FILES, data = { ['data/options.json'] = '{"store":"boards"}' }, config = function(c)
    c.Stores = { { coords = H.vec(0, 0, 0), radius = 3.0 } }
    c.Rooms = { { job = 'police', coords = H.vec(5, 0, 0), radius = 2.0 } }
  end })
  t.answer.room = { outfits = {}, max = 10, presets = {}, groups = { police = true } }
  t.answer.pack = { cash = 5, bank = 6 }
  t.job = { name = 'police', grade = 1, onDuty = true }
  t.e.callNui('ready')
  local m = openStore(t)
  H.eq({ m.shop, m.store.cash, m.store.bank }, { 'boards', 5, 6 })
  for _, c in ipairs(m.cats) do
    if c.key == 'tops' then H.eq({ c.one, c.part }, { 'Top', '11' }) end
    if c.key == 'hats' then H.eq({ c.one, c.part }, { 'Hat', 'p0' }) end
  end
  nui(t, 'close')
  t.e.advance(1000)
  H.eq(openRoom(t).shop, nil)
end)

H.test('the store opens with prices, texts and no changing-room categories', function()
  local t, _, e = new()
  local m = openStore(t)
  H.eq(m.gender, 'm')
  H.eq(m.texts.ui_exit, 'Exit')
  H.eq(m.store.default, 100)
  H.eq(m.store.locker, nil)
  for _, c in ipairs(m.cats) do H.no(c.key == 'gear') end
  H.eq({ e.nuiFocus, t.screen }, { true, true })
  nui(t, 'close')
  H.eq({ e.nuiFocus, t.screen }, { false, false })
end)

H.test('pack names and the filter name come from the config', function()
  local t = new(function(c)
    c.PackLabels = { { '^[Pp]ack_[mM](%d+)$', 'My clothes %s' } }
    c.CustomLabel = 'My server'
  end)
  local m = openStore(t)
  H.eq(m.labels.custom, 'My server')
  H.eq({ m.labels.packs.pack_m1, m.labels.packs[''] }, { 'My clothes 1' })
  H.eq(m.lang, 'en')
end)

H.test('the store does not open on another model, while down, or twice', function()
  local t, ped = new()
  ped.model = 5
  H.eq(openStore(t), nil)
  H.eq(t.notes[1][2], 'only_freemode')
  ped.model = W.MALE
  t.busy = true
  H.eq(openStore(t), nil)
  t.busy = false
  openStore(t)
  H.no(t.spots[1].canUse())
  local r = t.e.spawn(t.e.Menu.open, 'gift')
  H.eq({ r.values[1], t.e.Menu.mode }, { false, 'store' })
end)

H.test('a ped that changes while trying on keeps what is tried on', function()
  local t, ped = new()
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  openStore(t)
  nui(t, 'wear', { cat = 'hats', coll = 'pack_m2', li = 8, tex = 0 })
  t.all(t.pedChanged)
  t.e.advance(1000)
  H.eq(ped.props[0][2], 8)
end)

H.test('closing puts the worn clothes back on', function()
  local t, ped = new()
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  openStore(t)
  nui(t, 'wear', { cat = 'hats', coll = 'pack_m2', li = 8, tex = 0 })
  H.eq(ped.props[0][2], 8)
  nui(t, 'close')
  H.eq(ped.props[0], { 'Pack_M1', 3, 0 })
end)

H.test('trying on and taking off: masks, hats, bags', function()
  local t, ped = new()
  openStore(t)
  nui(t, 'wear', { cat = 'masks', coll = 'pack_m1', li = 7, tex = 0 })
  H.eq({ ped.comps[1][1], ped.comps[1][2] }, { 'Pack_M1', 7 })
  nui(t, 'wear', { cat = 'masks', none = true })
  H.eq({ ped.comps[1][1], ped.comps[1][2] }, { '', 0 })
  nui(t, 'wear', { cat = 'hats', coll = 'pack_m1', li = 3, tex = 0 })
  nui(t, 'wear', { cat = 'hats', none = true })
  H.eq(ped.props[0], nil)
  nui(t, 'wear', { cat = 'bags', coll = 'pack_m2', li = 4, tex = 0 })
  nui(t, 'wear', { cat = 'bags', none = true })
  H.eq({ ped.comps[5][1], ped.comps[5][2] }, { '', 0 })
end)

H.test('nothing on shows as none, tops keep their real piece', function()
  local t = new()
  openStore(t)
  nui(t, 'wear', { cat = 'masks', none = true })
  H.eq(nui(t, 'items', { cat = 'masks' }).current.li, -1)
  nui(t, 'wear', { cat = 'tops', coll = 'pack_m1', li = 2, tex = 0 })
  H.eq(nui(t, 'items', { cat = 'tops' }).current.li, 2)
end)

H.test('the store lists no hidden, removed or job pieces', function()
  local t = new()
  openStore(t)
  local masks = shown(nui(t, 'items', { cat = 'masks' }))
  H.ok(has(masks, 'pack_m1:142'))
  H.no(has(masks, 'pack_m1:143'))
  H.no(has(shown(nui(t, 'items', { cat = 'vests' })), 'pack_m1:7'))
end)

H.test('glove layers are listed under gloves and never under badges', function()
  local t = new()
  openStore(t)
  H.no(has(shown(nui(t, 'items', { cat = 'decals' })), 'pack_m3:2'))
  local g = nui(t, 'items', { cat = 'gloves' })
  H.eq(#g.items, 3)
  H.eq(g.current.li, -1)
  nui(t, 'wear', { cat = 'gloves', coll = 'pack_m3', li = 2, tex = 1 })
  H.eq(nui(t, 'items', { cat = 'gloves' }).current.li, 2)
  H.eq(nui(t, 'items', { cat = 'decals' }).current.li, -1)
end)

H.test('the menu may ask for the crop top', function()
  local t = new()
  openStore(t)
  H.eq(nui(t, 'shirt', { mode = 'crop' }).state.shirt, 'crop')
  H.eq(nui(t, 'shirt', { mode = 'nope' }).state.shirt, 'crop')
end)

H.test('a belt is kept by the automatic undershirt and removed by None', function()
  local t, ped = new()
  openRoom(t)
  ped.comps[11] = { 'Pack_M1', 2, 0 }
  nui(t, 'arm', { mode = 'auto' })
  nui(t, 'wear', { cat = 'gear', coll = 'pack_m3', li = 105, tex = 0 })
  H.eq(ped.comps[8][2], 105)
  H.ok(nui(t, 'shirt', { mode = 'auto' }).match.gear)
  H.eq(ped.comps[8][2], 105)
  nui(t, 'wear', { cat = 'tops', coll = 'pack_m1', li = 2, tex = 0 })
  H.eq(ped.comps[8][2], 105)
  nui(t, 'wear', { cat = 'gear', none = true })
  H.eq({ ped.comps[8][1], ped.comps[8][2] }, { 'pack_m2', 10 })
end)

H.test('civilian clothes have no belt', function()
  local t, ped = new()
  ped.comps[8] = { 'pack_m3', 105, 0 }
  t.worn({ top = { 'pack_m1', 2, 0, 'auto', 0 } })
  H.eq(ped.comps[8][2], 10)
end)

H.test('police room: a slot with job pieces lists only those, others are civilian', function()
  local t = new()
  local m = openRoom(t)
  H.ok(m.store.locker)
  H.eq(shown(nui(t, 'items', { cat = 'masks' })), { 'pack_m1:143' })
  H.eq(shown(nui(t, 'items', { cat = 'tops' })), { 'pack_m1:124', 'pack_m1:125' })
  H.eq(shown(nui(t, 'items', { cat = 'hats' })), { 'pack_m1:94' })
  H.ok(#shown(nui(t, 'items', { cat = 'shoes' })) > 100)
  local gear = nui(t, 'items', { cat = 'gear' }).items
  H.eq(#gear, 2)
  H.ok(gear[1].none)
  H.eq(gear[2].group, 'job')
end)

H.test('a job without gear of its own gets the civilian gear', function()
  local t = new()
  t.answer.room.groups = { fire = true }
  openRoom(t)
  local gear = nui(t, 'items', { cat = 'gear' }).items
  H.eq({ #gear, gear[2].group }, { 2, 'civ' })
  H.eq(shown(nui(t, 'items', { cat = 'vests' })), { 'pack_m1:7' })
end)

H.test('a refused room says why and stays closed', function()
  local t, _, e = new()
  t.answer.room = function() return false, 'room_off_duty' end
  H.eq(openRoom(t), nil)
  H.eq(t.notes[1], { 'error', 'room_off_duty' })
  H.no(e.nuiFocus)
end)

H.test('the room prompt is only for its job', function()
  local t = new()
  H.ok(t.spots[3].canUse())
  t.job = { name = 'taxi', grade = 1 }
  H.no(t.spots[3].canUse())
end)

H.test('wearing an outfit, saving what is on, back to civilian', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'auto', 0 } })
  openRoom(t)
  t.answer.roomWear = { name = 'A', pieces = { ['11'] = { 'pack_m1', 124, 0 } } }
  H.ok(nui(t, 'locker', { act = 'wear', id = 1 }).ok)
  H.eq(ped.comps[11][2], 124)
  H.ok(nui(t, 'locker', { act = 'save', name = 'B' }).ok)
  local sent = t.sentCalls[#t.sentCalls - 1]
  H.eq({ sent[1], sent[2], sent[3]['11'][2], sent[4] }, { 'roomSave', 'B', 124, false })
  nui(t, 'close')
  H.eq(ped.comps[11][2], 124)
  t.e.advance(20000)
  openRoom(t)
  H.ok(nui(t, 'locker', { act = 'civil' }).ok)
  H.eq(ped.comps[11][2], 2)
  nui(t, 'close')
  H.eq(t.e.Match.state.arm, 'auto')
end)

H.test('what was put on in the room by hand stays on as a uniform', function()
  local t, ped = new()
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  openRoom(t)
  nui(t, 'wear', { cat = 'hats', coll = 'pack_m1', li = 94, tex = 0 })
  nui(t, 'close')
  H.eq(ped.props[0][2], 94)
  ped.props[0] = nil
  t.all(t.pedChanged)
  t.e.advance(500)
  H.eq(ped.props[0][2], 94)
end)

H.test('opening and closing the room without a change is no uniform', function()
  local t, ped = new()
  t.worn({ hat = { 'pack_m1', 3, 0 } })
  openRoom(t)
  nui(t, 'close')
  H.eq(t.e.Match.state.arm, 'auto')
  H.eq(ped.props[0][2], 3)
end)

H.test('room errors reach the page as text', function()
  local t = new()
  openRoom(t)
  t.answer.roomSave = function() return false, 'room_limit', 10 end
  local r = nui(t, 'locker', { act = 'save', name = 'B' })
  H.eq({ r.ok, r.message }, { false, 'You can save 10 outfits. Delete one first.' })
  H.no(nui(t, 'locker', { act = 'nope' }).ok)
end)

H.test('the room page works only in the room', function()
  local t = new()
  openStore(t)
  H.no(nui(t, 'locker', { act = 'civil' }).ok)
end)

H.test('buying passes the choice on and reports the reason', function()
  local t = new()
  openStore(t)
  t.answer.buy = function() return true, 140 end
  local r = nui(t, 'buy', { basket = { { cat = 'tops' } }, pay = 'cash', wearNow = true })
  H.eq({ r.ok, r.total }, { true, 140 })
  local c = t.sentCalls[#t.sentCalls]
  H.eq({ c[1], c[3], c[4], c[5] }, { 'buy', 'cash', true, false })
  t.answer.buy = function() return false, 'money' end
  H.eq(nui(t, 'buy', { basket = {}, pay = 'cash' }).why, 'money')
end)

H.test('the free menu opens anywhere, is free and ends its grant', function()
  local t, _, e = new()
  e.fire('purefx_wardrobe:adminOpen', '')
  H.eq(lastMessage(t, 'open'), nil)
  e.fire('purefx_wardrobe:adminOpen', 65535)
  H.ok(lastMessage(t, 'open').store.gift)
  nui(t, 'buy', { basket = { {} } })
  H.eq(t.sentCalls[#t.sentCalls][5], true)
  nui(t, 'close')
  H.eq(t.called('giftDone'), 1)
end)

H.test('the first outfit opens after the creator, cannot be closed, and is sent', function()
  local t, _, e = new()
  t.answer.starterNeeded = true
  t.answer.prices.admin = true
  t.all(t.done)
  e.advance(100)
  local m = lastMessage(t, 'open')
  H.ok(m.store.starter)
  H.eq(m.store.required, { 'tops', 'legs', 'shoes' })
  H.eq(m.store.admin, false)
  nui(t, 'close')
  H.ok(e.nuiFocus)
  H.eq(t.settled, nil)
  t.answer.starter = true
  H.ok(nui(t, 'starter', { pieces = { {} } }).ok)
  H.no(e.nuiFocus)
  H.eq(t.settled, 1)
end)

H.test('with no first outfit due, the creator bridge hears at once that the new character is settled', function()
  local t, _, e = new()
  t.answer.starterNeeded = false
  t.all(t.loaded)
  e.advance(5000)
  H.eq(t.settled, nil)
  t.all(t.done)
  e.advance(100)
  H.eq({ t.settled, lastMessage(t, 'open') }, { 1, nil })
end)

H.test('the first outfit opens once for a save and an answer that comes twice', function()
  local t, _, e = new()
  t.answer.starterNeeded = true
  t.callWait = 50
  t.all(t.done)
  t.all(t.done)
  e.advance(1000)
  local n = 0
  for _, m in ipairs(e.nuiMessages) do if m.action == 'open' then n = n + 1 end end
  H.eq({ n, t.called('starterNeeded') }, { 1, 1 })
end)

H.test('after a login it waits until nothing else holds the screen', function()
  local t, _, e = new()
  t.answer.starterNeeded = true
  e.nuiFocus = true
  t.all(t.loaded)
  e.advance(10000)
  H.eq(lastMessage(t, 'open'), nil)
  e.nuiFocus, t.creatorOpen = false, true
  e.advance(10000)
  H.eq(lastMessage(t, 'open'), nil)
  t.creatorOpen = false
  e.advance(5000)
  H.ok(lastMessage(t, 'open'))
end)

H.test('Back goes to the creator and keeps the pieces', function()
  local t, _, e = new()
  t.answer.starterNeeded = true
  t.all(t.done)
  e.advance(100)
  H.no(lastMessage(t, 'open').store.back)
  nui(t, 'starterBack', { pieces = { { cat = 'tops' } } })
  H.eq(t.reopened, nil)
  t.canReopen = true
  nui(t, 'starterBack', { pieces = { { cat = 'tops' } } })
  H.eq(t.reopened, 1)
  e.advance(10000)
  t.all(t.done)
  e.advance(100)
  local m = lastMessage(t, 'open')
  H.ok(m.store.back)
  H.eq(m.store.keep, { { cat = 'tops' } })
end)

H.test('looking without clothes puts everything back', function()
  local t, ped = new()
  openStore(t)
  ped.comps[11], ped.comps[4] = { 'Pack_M1', 2, 1 }, { 'pack_m2', 6, 0 }
  H.ok(nui(t, 'strip', { part = 'top', on = true }).strip.top)
  H.eq(ped.comps[11][2], 15)
  nui(t, 'strip', { part = 'top', on = false })
  H.eq(ped.comps[11], { 'Pack_M1', 2, 1 })
  nui(t, 'strip', { part = 'legs', on = true })
  nui(t, 'wear', { cat = 'legs', coll = 'pack_m2', li = 9, tex = 0 })
  nui(t, 'strip', { part = 'legs', on = false })
  H.eq(ped.comps[4][2], 9)
end)

H.test('bad page messages do nothing', function()
  local t = new()
  openStore(t)
  for _, n in ipairs({ 'items', 'wear', 'buy', 'setPrices', 'starter', 'locker', 'strip', 'shirt', 'arm', 'cam' }) do H.ok(nui(t, n, {}) ~= nil, n) end
end)

H.test('stopping the resource frees the player', function()
  local t, _, e = new()
  openStore(t)
  e.fire('onResourceStop', '', 'purefx_wardrobe')
  H.eq({ e.nuiFocus, t.screen }, { false, false })
end)

H.test('the page sets prices only for an admin with a menu open', function()
  for _, c in ipairs({ { false, nil, 0 }, { false, 'store', 0 }, { true, 'starter', 0 }, { true, 'store', 1 } }) do
    local t = W.new({ files = { 'ped', 'match', 'motion', 'dress', 'camera', 'menu', 'store' } })
    t.answer.prices = { prices = {}, list = {}, default = 100, admin = c[1] }
    t.e.callNui('ready')
    if c[2] then t.e.spawn(t.e.Menu.open, c[2]) end
    t.e.callNui('setPrices', { keys = { 'cat|m|tops' }, price = 0 })
    local n = 0
    for _, x in ipairs(t.sentCalls) do if x[1] == 'setPrices' then n = n + 1 end end
    H.eq(n, c[3], tostring(c[1]) .. ' ' .. tostring(c[2]))
    if c[3] == 1 then
      t.e.Menu.hide()
      H.no(t.e.callNui('setPrices', { keys = { 'cat|m|tops' }, price = 0 }).ok)
    end
  end
end)

local function inRoom(civil, look)
  local t, ped = new()
  t.worn(civil)
  t.e.Dress.uniform(look)
  local function on() return { ped.comps[3][1], ped.comps[3][2], ped.comps[8][1], ped.comps[8][2] } end
  local before = on()
  openRoom(t)
  nui(t, 'match')
  nui(t, 'wear', { cat = 'shoes', coll = '', li = 5, tex = 0 })
  local inside = on()
  nui(t, 'close')
  return before, inside, on(), t, ped
end

H.test('room: opening it in a uniform changes neither its arms nor its undershirt', function()
  local shirt = { 'pack_m2', 20, 0 }
  local before, inside, after = inRoom({ top = { 'pack_m1', 2, 0, 'none', 0 }, gloves = { 'pack_m3', 2, 0 } }, { ['11'] = { 'pack_m1', 30, 0 }, ['3'] = { '', 4, 0 }, ['8'] = shirt, ['10'] = { '', 0, 0 } })
  H.eq({ before, inside, after }, { { '', 4, 'pack_m2', 20 }, { '', 4, 'pack_m2', 20 }, { '', 4, 'pack_m2', 20 } })
  before, inside, after = inRoom({ top = { 'pack_m1', 2, 0, 'none', 0 } }, { ['11'] = { 'pack_m1', 30, 0 }, ['3'] = { 'pack_m4', 1, 0 }, ['8'] = shirt, ['10'] = { 'pack_m3', 2, 0 } })
  H.eq({ before, inside, after }, { { 'pack_m4', 1, 'pack_m2', 20 }, { 'pack_m4', 1, 'pack_m2', 20 }, { 'pack_m4', 1, 'pack_m2', 20 } })
end)

H.test('room: a new top over a uniform brings its own undershirt', function()
  local _, _, _, t, ped = inRoom({}, { ['11'] = { 'pack_m1', 30, 0 }, ['3'] = { '', 4, 0 }, ['8'] = { '', 15, 0 } })
  openRoom(t)
  nui(t, 'wear', { cat = 'tops', coll = 'pack_m1', li = 2, tex = 0 })
  H.eq({ ped.comps[8][1], ped.comps[8][2] }, { 'pack_m2', 10 })
end)

H.test('store: gloves tried on over a uniform do not follow it out', function()
  local t, ped = new()
  t.worn({ top = { 'pack_m1', 2, 0, 'none', 0 } })
  t.e.Dress.uniform({ ['11'] = { 'pack_m1', 30, 0 }, ['3'] = { '', 4, 0 }, ['8'] = { '', 15, 0 }, ['10'] = { '', 0, 0 } })
  openStore(t)
  nui(t, 'wear', { cat = 'gloves', coll = 'pack_m3', li = 2, tex = 0 })
  nui(t, 'close')
  H.eq({ ped.comps[3], t.e.Match.state.glove }, { { '', 4, 0 }, nil })
end)

H.test('nothing opens over the character creator or a shop', function()
  local t, _, e = new()
  e.Creator.open = true
  e.fire('purefx_wardrobe:adminOpen', 65535)
  openStore(t)
  H.eq({ openRoom(t), e.nuiFocus }, { nil, nil })
  for _, s in ipairs(t.spots) do H.no(s.canUse()) end
  e.Creator.open = false
  H.ok(openStore(t))
end)

H.test('a logout closes the menu, also while it is still opening', function()
  local t, _, e = new()
  local frozen
  e.FreezeEntityPosition = function(_, on) frozen = on end
  openStore(t)
  H.eq({ frozen, e.nuiFocus }, { true, true })
  t.all(t.unloaded)
  H.eq({ frozen, e.nuiFocus, e.Menu.mode }, { false, false, nil })
  t.callWait = 100
  openStore(t)
  t.all(t.unloaded)
  e.advance(2000)
  H.eq({ frozen, e.nuiFocus, e.Menu.mode }, { false, false, nil })
end)

H.test('the first outfit is tried again when it could not open, and dropped once it is not due any more', function()
  local t, _, e = new()
  t.answer.starterNeeded = true
  local prices = t.answer.prices
  t.answer.prices = false
  t.all(t.done)
  e.advance(1500)
  H.eq({ lastMessage(t, 'open'), t.settled }, { nil, nil })
  t.answer.prices = prices
  e.advance(1500)
  H.ok(lastMessage(t, 'open').store.starter)
  t, _, e = new()
  t.answer.starterNeeded = true
  openStore(t)
  t.all(t.done)
  e.advance(3000)
  H.eq(e.Menu.mode, 'store')
  t.answer.starterNeeded = false
  e.advance(3000)
  H.eq({ e.Menu.mode, t.settled }, { 'store', 1 })
end)

H.test('the store starts a piece on its first real colour and skips the placeholders', function()
  local t = new()
  openStore(t)
  for _, c in ipairs(nui(t, 'items', { cat = 'shoes' }).collections) do
    if c.name == '' then H.ok(#c.first > 0) else H.eq(c.first, {}) end
  end
  H.eq(nui(t, 'wear', { cat = 'tops', coll = '', li = 5, tex = 0 }).skip, { 3 })
end)
