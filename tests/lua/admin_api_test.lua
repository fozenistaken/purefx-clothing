local H = require('harness')
local F = require('fakes')
local json = require('json')

local FILES = { ['data/script_data.json'] = '{"pieces":{"m:pack_m1:11:8":{"job":"police"}}}' }
for _, f in ipairs({ 'match_m', 'match_f', 'gloves_m', 'gear_m', 'handless_m', 'items' }) do FILES['data/' .. f .. '.json'] = '{}' end

local CLIENT = H.readFile(H.resource .. 'admin/client.lua')

local function callNames()
  local out = {}
  for name in CLIENT:match('ipairs%(({.-})%)'):gmatch("'(%w+)'") do out[#out + 1] = name end
  return out
end

local function setup()
  local e = H.new({ files = FILES, globals = { GetPlayerPed = function(s) return s end, GetEntityModel = function() return H.joaat('mp_m_freemode_01') end, GetEntityCoords = function() return H.vec(0, 0, 0) end } })
  e.load('config.lua')
  e.Config.Stores = { { coords = H.vec(0, 0, 0), radius = 3.0 } }
  e.Config.Rooms = { { job = 'police', coords = H.vec(50, 0, 0), radius = 2.0 } }
  e.Config.Shops.barber.places = { { coords = H.vec(70, 0, 0), radius = 3.0 } }
  for _, f in ipairs({ 'locale', 'pieces', 'live', 'look' }) do e.load('shared/' .. f .. '.lua') end
  e.load('server/guard.lua')
  local t = { e = e, db = F.db(e), inv = F.inventory(e), fw = F.framework(e), ui = F.ui(e) }
  e.Bridge = { framework = t.fw.impl, inventory = t.inv.impl, ui = t.ui.impl, names = { framework = 'qbox' }, onReady = function(fn) fn() end }
  for _, f in ipairs({ 'live', 'records', 'worn', 'prices', 'store', 'starter', 'rooms', 'api' }) do e.load('server/' .. f .. '.lua') end
  e.Remap = { status = function() return { files = {}, done = {} } end }
  for _, fn in ipairs(t.fw.loaded) do
    e.spawn(fn, 1, 'A')
    e.spawn(fn, 2, 'B')
  end
  e.advance(2000)
  function t.call(name, ...) return t.ui.call('admin', 1, name, ...) end
  return t
end

local TOP = { g = 'm', cat = 'tops', coll = 'pack_m1', li = 1, tex = 0 }
local PLACE = { coords = { x = 9, y = 9, z = 9 }, radius = 3, job = 'police' }

local ARGS = {
  getLog = { nil, 50 }, setSetting = { 'defaultPrice', 5 }, resetSetting = { 'defaultPrice' }, getPiece = { TOP }, setPiece = { TOP, { hidden = true } }, resetPiece = { TOP },
  setPrice = { TOP, 5 }, setPrices = { { 'cat|m|tops' }, 5 }, setSale = { 'all', 10 }, setStore = { nil, PLACE }, removeStore = { 'config:0.0,0.0,0.0' }, resetStore = { 'config:0.0,0.0,0.0' },
  setRoom = { nil, PLACE }, removeRoom = { 'config:50.0,0.0,0.0' }, resetRoom = { 'config:50.0,0.0,0.0' },
  setBarber = { nil, { coords = { x = 9, y = 9, z = 9 }, radius = 3, prices = { hair = 70 } } }, removeBarber = { 'config:70.0,0.0,0.0' }, resetBarber = { 'config:70.0,0.0,0.0' }, setSurgeon = { nil, PLACE }, getWorn = { 2 }, getClothes = { 2 }, give = { 2, TOP, false }, take = { 2, 'x' }, takeOffAll = { 2 },
}

local function argsOf(name)
  local a = ARGS[name] or {}
  return a[1], a[2], a[3]
end

H.test('admin api: every call of the panel is refused for a player who is not an admin, and nothing changes', function()
  local t = setup()
  t.inv.give(2, 1, { uid = 'x', g = 'm', slot = 'top', coll = 'pack_m1', li = 1, tex = 0 })
  local names = callNames()
  H.ok(#names >= 30)
  for _, name in ipairs(names) do
    H.eq({ t.call(name, argsOf(name)) }, { false, 'not_allowed' }, name)
    local a, b, c = argsOf(name)
    H.eq({ t.call(name, a, b, c, { by = 2 }) }, { false, 'not_allowed' }, name .. ' with by')
  end
  H.eq({ t.db.prices, t.db.live, #t.db.audit, t.inv.uids(2), t.inv.uids(1) }, { {}, {}, 0, { 'x' }, {} })
end)

H.test('admin api: every call of the panel exists, and changes are logged with the admin\'s own name', function()
  local t = setup()
  t.fw.admins[1], t.fw.admins[2] = true, true
  for _, name in ipairs(callNames()) do
    local a, b, c = argsOf(name)
    H.ok(select(2, t.call(name, a, b, c, { by = 2 })) ~= 'not_allowed', name)
  end
  H.ok(#t.db.audit >= 10)
  for _, row in ipairs(t.db.audit) do H.eq(row.who, 'Player 1 (A)', row.what) end
end)

H.test('admin api: every answer of the panel can be sent to its page', function()
  local t = setup()
  t.fw.admins[1] = true
  t.inv.give(2, 1, { uid = 'x', g = 'm', slot = 'top', coll = 'pack_m1', li = 1, tex = 0 })
  local tables = 0
  for _, name in ipairs(callNames()) do
    local a, b, c = argsOf(name)
    local r = t.call(name, a, b, c)
    if type(r) == 'table' then tables = tables + 1 end
    H.plain(r, name)
  end
  H.ok(tables >= 10, tables .. ' answers were tables')
end)

H.test('admin api: an admin who loses the right is refused at the next call', function()
  local t = setup()
  t.fw.admins[1] = true
  H.ok(t.call('setPrice', TOP, 5))
  t.fw.admins[1] = nil
  H.eq({ t.call('setPrice', TOP, 6) }, { false, 'not_allowed' })
  H.eq(t.db.prices['m|pack_m1|jbib|1|0'], 5)
end)

H.test('admin api: while clothes are moved the panel can look but not change', function()
  local t = setup()
  t.fw.admins[1] = true
  t.e.Bridge.closed = true
  H.eq(t.call('getStatus').open, false)
  H.ok(t.call('getLog', nil, 50))
  H.eq({ t.call('setPrice', TOP, 5) }, { false, 'not_now' })
end)

H.test('admin api: a store added, moved, unmarked, removed and put back', function()
  local t = setup()
  t.fw.admins[1] = true
  local id = t.call('setStore', nil, { coords = { x = 5, y = 6, z = 7 }, radius = 3 })
  H.ok(id)
  H.eq(t.call('setStore', id, { coords = { x = 8, y = 6, z = 7 }, radius = 4, label = 'Pier', blip = false }), id)
  local function find(list, k)
    for _, p in ipairs(list) do if p.id == k then return p end end
  end
  local p = find(t.call('getStores', true), id)
  H.eq({ p.label, p.radius, p.blip, p.coords.x }, { 'Pier', 4.0, false, 8.0 })
  local own = 'config:0.0,0.0,0.0'
  H.ok(t.call('removeStore', own))
  H.eq({ find(t.call('getStores', true), own).removed, find(t.call('getStores'), own) }, { true, nil })
  H.ok(t.call('resetStore', own))
  H.no(find(t.call('getStores', true), own).removed)
  H.ok(t.call('removeStore', id))
  H.eq(find(t.call('getStores', true), id), nil)
  local room = t.call('getRooms', true)[1]
  H.eq(t.call('setRoom', room.id, { coords = { x = 1, y = 2, z = 3 }, radius = 2, job = 'police', minGrade = 2, onDutyOnly = true }), room.id)
  room = t.call('getRooms', true)[1]
  H.eq({ room.job, room.minGrade, room.onDutyOnly, room.changed }, { 'police', 2, true, true })
end)

H.test('admin api: many pieces at once, back to the app, and prices', function()
  local t = setup()
  t.fw.admins[1] = true
  local list = {}
  for i = 1, 500 do list[i] = { key = 'm:pack_m1:11:' .. i } end
  H.ok(t.call('setPieces', list, { hidden = true, notForSale = true }))
  H.eq({ t.call('getPiece', list[500]).hidden, t.call('getPiece', list[1]).notForSale, #t.db.audit }, { true, true, 1 })
  H.ok(t.call('resetPieces', list))
  H.eq(t.call('getPiece', list[500]).hidden, false)
  list[501] = { key = 'm:pack_m1:11:501' }
  H.eq({ t.call('setPieces', list, { hidden = true }) }, { false, 'piece' })
  H.ok(t.call('setPrices', { 'm|pack_m1|jbib|1', 'm|pack_m1|jbib|1|2', 'cat|f|tops' }, 0))
  H.eq(t.call('getPrices')['cat|f|tops'], 0)
  H.ok(t.call('setPrices', { 'cat|f|tops' }, nil))
  H.eq(t.call('getPrices')['cat|f|tops'], nil)
end)

H.test('admin api: every setting of the panel is taken as the page sends it, and goes back', function()
  local t = setup()
  t.fw.admins[1] = true
  local before = t.call('getSettings')
  for name, v in pairs({
    starterEnabled = false, starterRequired = {}, defaultPrice = 0, itemWeight = 5000, maxBasket = 100, maxOwned = 1, payWith = { 'bank' }, giveShows = 'name',
    jobGroups = { police = { 'sheriff' }, other = {} },
    roomPresets = { police = { { name = 'Riot', model = 'm', pieces = { top = { '', 0, 1 }, undershirt = { 'pack_m1', 3, 0 }, arms = { '', 4, 1 } } } } },
    categories = { { key = 'hats', label = 'Headwear', cam = 'face', keep = false, off = true }, { key = 'tops', cam = 'torso', keep = true, off = false } },
  }) do
    H.ok(t.call('setSetting', name, v), name)
    if name ~= 'categories' then H.eq(t.call('getSettings')[name], v, name) end
    H.ok(t.call('resetSetting', name), name)
    H.eq(t.call('getSettings')[name], before[name], name .. ' back')
  end
  for name, v in pairs({ payWith = {}, maxBasket = 101, maxOwned = 0, giveShows = 'all', itemWeight = 5001, roomPresets = { police = { { name = '', model = 'm', pieces = {} } } } }) do
    H.eq({ t.call('setSetting', name, v) }, { false, 'value' }, name)
  end
end)

H.test('admin api: give, take and take off reach the player, not another character on the same id', function()
  local t = setup()
  t.fw.admins[1] = true
  local uid = t.call('give', 2, { key = 'm:pack_m1:11:1', tex = 0 }, false, { char = 'B' })
  H.eq(t.inv.uids(2), { uid })
  local row = t.db.audit[1]
  H.eq({ row.who, row.detail.target.char, row.detail.note.key }, { 'Player 1 (A)', 'B', 'm:pack_m1:11:1' })
  H.eq({ t.call('take', 2, uid, { char = 'Z' }) }, { false, 'player' })
  H.eq({ t.call('give', 2, { key = 'm:pack_m1:11:1', tex = 0 }, false, { char = 'Z' }) }, { false, 'player' })
  H.eq(t.inv.uids(2), { uid })
  H.ok(t.call('give', 2, { key = 'm:pack_m1:11:2', tex = 0 }, true, { char = 'B' }))
  H.eq({ t.call('takeOffAll', 2, { char = 'Z' }) }, { false, 'player' })
  H.eq(t.call('getWorn', 2).top.li, 2)
  H.ok(t.call('takeOffAll', 2, { char = 'B' }))
  H.eq(t.call('getWorn', 2).top, nil)
  H.ok(t.call('take', 2, uid, { char = 'B' }))
  H.eq(#t.inv.uids(2), 1)
  H.eq(#t.call('getPlayers'), 2)
end)

H.test('admin api: an own marker look is kept as the page sends it, and the setting takes a look or false', function()
  local t = setup()
  t.fw.admins[1] = true
  local look = { sprite = 100, colour = 5, scale = 0.9 }
  local id = t.call('setStore', nil, { coords = { x = 5, y = 6, z = 7 }, radius = 3, blip = look })
  local function find(list)
    for _, p in ipairs(list) do if p.id == id then return p end end
  end
  H.eq(find(t.call('getStores', true)).blip, look)
  H.ok(t.call('setStore', id, { coords = { x = 8, y = 6, z = 7 }, radius = 3, blip = look }))
  H.eq(find(t.call('getStores', true)).blip, look)
  id = t.call('setRoom', nil, { coords = { x = 5, y = 6, z = 7 }, radius = 3, job = 'police', blip = look })
  H.eq(find(t.call('getRooms', true)).blip, look)
  for _, v in ipairs({ look, false }) do
    H.ok(t.call('setSetting', 'blip', v))
    H.eq(t.call('getSettings').blip, v)
  end
end)

H.test('admin texts: every text of the panel exists in both languages and is used', function()
  local en, tr = json.decode(H.readFile(H.resource .. 'locales/en.json')), json.decode(H.readFile(H.resource .. 'locales/tr.json'))
  local code = CLIENT
  for _, f in ipairs({ 'core', 'shell', 'look', 'home', 'pieces', 'picker', 'prices', 'places', 'players', 'jobs', 'rules', 'log' }) do code = code .. (H.readFile(H.resource .. 'html/admin/' .. f .. '.js') or '') end
  for key in code:gmatch("'(adm_[%l%d_]*[%l%d])'") do
    H.ok(en[key], 'en ' .. key)
    H.ok(tr[key], 'tr ' .. key)
  end
  for key in pairs(en) do
    local made = key:match('^adm_%l+_')
    if key:sub(1, 4) == 'adm_' and not (made and code:find("'" .. made .. "' +", 1, true)) then H.ok(code:find("'" .. key .. "'", 1, true), key .. ' is not used') end
  end
end)

H.test('admin api: an action meant for a player who left does nothing to the one who got the same server id', function()
  local t = setup()
  t.fw.admins[1] = true
  t.inv.impl.open = function() t.opened = true end
  local old = t.call('getPlayers')[2]
  H.eq({ old.src, old.char }, { 2, 'B' })
  t.fw.chars[2] = nil
  for _, fn in ipairs(t.fw.unloaded) do t.e.spawn(fn, 2, 'B') end
  H.eq({ t.call('give', 2, TOP, false, { char = old.char }) }, { false, 'player' }, 'nobody has the id')
  t.fw.chars[2] = 'Z'
  for _, fn in ipairs(t.fw.loaded) do t.e.spawn(fn, 2, 'Z') end
  t.e.advance(2000)
  t.inv.give(2, 1, { uid = 'x', g = 'm', slot = 'top', coll = 'pack_m1', li = 1, tex = 0 })
  local sent = #t.e.sent
  for name, a in pairs({ give = { TOP, false }, take = { 'x' }, takeOffAll = {}, wear = { 1 }, takeOff = { 'top' }, openStore = { 30 }, openRoom = { 30 }, openScreen = {}, openInventory = {} }) do
    local list = { 2, a[1], a[2] }
    local count = 1 + #a
    list[count + 1] = { char = old.char }
    H.eq({ t.call(name, table.unpack(list, 1, count + 1)) }, { false, 'player' }, name)
  end
  H.eq({ t.inv.uids(2), #t.e.sent, #t.db.audit, t.opened }, { { 'x' }, sent, 0 })
  H.ok(t.call('take', 2, 'x', { char = 'Z' }))
end)

H.test('admin panel: every action on a player sends the character it was meant for', function()
  local n = 0
  for _, f in ipairs({ 'core', 'shell', 'look', 'home', 'pieces', 'picker', 'prices', 'places', 'players', 'jobs', 'rules', 'log' }) do
    for line in H.readFile(H.resource .. 'html/admin/' .. f .. '.js'):gmatch('[^\n]+') do
      for name in line:gmatch("A%.call%('(%w+)'") do
        if name == 'wear' or name:match('^takeOff') or name == 'give' or name == 'take' or name == 'openStore' or name == 'openRoom' or name == 'openScreen' or name == 'openInventory' then
          n = n + 1
          H.ok(line:find("A%.call%('" .. name .. "', p%.src.*, opts%(p%)%)"), f .. ': ' .. name)
        end
      end
    end
  end
  H.eq(n, 3)
  H.ok(H.readFile(H.resource .. 'html/admin/players.js'):find('const opts = p => ({ char: p.char });', 1, true))
end)

H.test('admin api: a shop place keeps its own prices, only for its own services and in range', function()
  local t = setup()
  t.fw.admins[1] = true
  local id = t.call('setBarber', nil, { coords = { x = 1, y = 2, z = 3 }, radius = 3, prices = { hair = 70, beard = 0 } })
  local function find()
    for _, p in ipairs(t.call('getBarbers', true)) do if p.id == id then return p end end
  end
  H.eq(find().prices, { hair = 70, beard = 0 })
  for _, bad in ipairs({ { nose = 5 }, { hair = -1 }, { hair = 10000001 }, 'x' }) do
    H.eq({ t.call('setBarber', id, { coords = { x = 1, y = 2, z = 3 }, radius = 3, prices = bad }) }, { false, 'value' })
  end
  local svc = t.call('getShopServices')
  H.eq({ svc.barber.services[1].key, svc.barber.services[1].price, svc.surgeon.blip.sprite }, { 'hair', 40, 61 })
end)
